using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Norrsken.Glimt.Generator;

/// <summary>
/// Turns each .csjsx file into C#, and each page into JavaScript for the browser as well. The JavaScript becomes a string
/// in the app, so there is nothing else to build or publish.
/// </summary>
[Generator]
public sealed class GlimtGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor InvalidMarkup = Error("GLIMT001", "Invalid markup");
    private static readonly DiagnosticDescriptor MissingPage = Error("GLIMT002", "Missing page method");
    private static readonly DiagnosticDescriptor NotInBrowser = Error("GLIMT003", "Not available in a page");

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var project = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            options.GlobalOptions.TryGetValue("build_property.ProjectDir", out var directory) ? directory : "");
        var files = context.AdditionalTextsProvider
            .Where(static file => file.Path.EndsWith(".csjsx"))
            .Combine(project)
            .Select(static (input, cancellation) => SourceFile.Read(input.Left, input.Right, cancellation));
        context.RegisterSourceOutput(files, static (output, file) => file.AddTo(output));

        var styles = context.AdditionalTextsProvider
            .Where(static file => file.Path.EndsWith(".css"))
            .Select(static (file, cancellation) => (file.Path, Text: file.GetText(cancellation)?.ToString() ?? ""));
        var models = context.SyntaxProvider.ForAttributeWithMetadataName(
            "Norrsken.PageAttribute",
            static (_, _) => true,
            static (syntax, _) => (
                Page: syntax.Attributes[0].ConstructorArguments[0].Value as string,
                Type: syntax.TargetSymbol.ToDisplayString()));
        context.RegisterImplementationSourceOutput(
            files.Collect().Combine(styles.Collect()).Combine(models.Collect()).Combine(context.CompilationProvider),
            static (output, input) =>
            {
                var (((files, styles), models), compilation) = input;
                if (files.IsEmpty)
                {
                    return;
                }

                // The other files can use each other, and what they are turned into isn't in the compilation yet.
                var options = (CSharpParseOptions)compilation.SyntaxTrees.First().Options;
                var trees = files.Where(f => f.Code is not null)
                    .SelectMany(f => new[] { f.Code!, f.Markup! })
                    .Select(code => CSharpSyntaxTree.ParseText(code, options, cancellationToken: output.CancellationToken));
                compilation = compilation.AddSyntaxTrees(trees);
                var pieces = files.SelectMany(f => f.Pieces).ToDictionary(p => p.Key, p => p.Value);
                var reported = new HashSet<string>();
                foreach (var file in files)
                {
                    if (file.Code is not null && models.FirstOrDefault(m => $"Pages/{m.Page}" == file.Name) is { Page: { } name } model)
                    {
                        AddPage(output, compilation, file, name, model.Type, pieces, styles, reported);
                    }
                }
            });
    }

    private static void AddPage(
        SourceProductionContext output, Compilation compilation, SourceFile file, string name, string modelName,
        IReadOnlyDictionary<string, Piece> pieces, ImmutableArray<(string Path, string Text)> styles, HashSet<string> reported)
    {
        var model = compilation.GetTypeByMetadataName(modelName);
        var method = file.PageClass is null ? null : compilation.GetTypeByMetadataName(file.PageClass)?.GetMembers("Page").OfType<IMethodSymbol>()
            .FirstOrDefault(m => m is { IsStatic: true, Parameters.Length: 1 } && SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, model));
        if (method is null || model is null)
        {
            output.ReportDiagnostic(Diagnostic.Create(MissingPage, file.Start,
                $"The page needs a static class '{Path.GetFileName(file.Name)}' with the method 'public static View Page({modelName} model)'."));
            return;
        }

        var hasErrors = false;
        var translator = new Translator(compilation, pieces, (location, message) =>
        {
            hasErrors = true;
            // Locations in a file with markup are about what it was turned into, which has the same lines.
            var span = location.GetMappedLineSpan();
            location = span.HasMappedPath ? Location.Create(span.Path, default, span.Span) : location;
            if (reported.Add($"{location.GetLineSpan()} {message}"))
            {
                output.ReportDiagnostic(Diagnostic.Create(NotInBrowser, location, message));
            }
        });
        var (script, writer) = translator.Page(method, model);
        if (hasErrors || translator.HasInvalidCode)
        {
            // The page isn't there without its JavaScript. The C# compiler tells what is wrong, if it isn't told already.
            return;
        }

        // A component's CSS comes along with the component.
        var style = string.Concat(translator.Files.Where(f => f.EndsWith(".csjsx")).Reverse()
            .SelectMany(f => styles.Where(s => s.Path == Path.ChangeExtension(f, ".css"))).Select(s => s.Text.TrimEnd() + "\n"));
        var modules = string.Concat(translator.Modules.Select(m =>
            $", ({Literal(m.Key)}, typeof({m.Value.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}).Assembly)"));
        output.AddSource($"{file.Id}.Page.g.cs", $$"""
            #nullable enable
            [assembly: global::Norrsken.DotNetPage(typeof(global::{{modelName}}), typeof(global::Norrsken.Glimt.Pages.{{file.Id}}))]

            namespace Norrsken.Glimt.Pages;

            internal sealed class {{file.Id}}() : global::Norrsken.Glimt.GlimtPage<global::{{modelName}}>(
                {{Literal(name)}}, usesDotNet: {{(Regex.IsMatch(script, @"\bnet\.") ? "true" : "false")}}, usesCulture: {{(script.Contains("net.setCulture(") ? "true" : "false")}}{{modules}})
            {
                protected override string Script => {{Literal(script)}};

                protected override string Style => {{Literal(style)}};

                protected override global::Norrsken.Glimt.View Page(global::{{modelName}} model) => global::{{file.PageClass}}.Page(model);

                {{Regex.Replace(writer.TrimEnd(), "\n(?!\r?\n)", "\n    ")}}
            }

            """);
    }

    private static string Literal(string text) => SymbolDisplay.FormatLiteral(text, true);

    private static DiagnosticDescriptor Error(string id, string title) =>
        new(id, title, "{0}", "Glimt", DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <summary>A .csjsx file, turned into C#.</summary>
    /// <param name="Path">Where the file is.</param>
    /// <param name="Name">The path from the project, without extension.</param>
    /// <param name="Id">The name as an identifier.</param>
    /// <param name="Code">The C#, or null when the markup is invalid.</param>
    /// <param name="Markup">The class that the C# calls in place of markup.</param>
    /// <param name="Pieces">The pieces of markup, by the methods in that class.</param>
    /// <param name="PageClass">The class with the same name as the file, if it has a Page method.</param>
    /// <param name="Error">What is wrong with the markup.</param>
    /// <param name="ErrorSpan">Where it is wrong.</param>
    private sealed record SourceFile(
        string Path, string Name, string Id, string? Code, string? Markup, ImmutableArray<KeyValuePair<string, Piece>> Pieces,
        string? PageClass, string? Error, LinePositionSpan ErrorSpan)
    {
        public static SourceFile Read(AdditionalText file, string projectDirectory, CancellationToken cancellation)
        {
            var source = file.GetText(cancellation)!;
            var name = file.Path.StartsWith(projectDirectory) ? file.Path.Substring(projectDirectory.Length) : file.Path;
            name = System.IO.Path.ChangeExtension(name, null).Replace('\\', '/').TrimStart('/');
            var id = new string([.. name.Select(c => char.IsLetterOrDigit(c) ? c : '_')]);
            try
            {
                var lowering = new JsxLowering(source.ToString(), $"{id}_Markup");
                var code = lowering.Run();
                var root = CSharpSyntaxTree.ParseText(code, cancellationToken: cancellation).GetCompilationUnitRoot(cancellation);
                return new(
                    file.Path, name, id,
                    $"#nullable enable\n#line 1 \"{file.Path}\"\n{code}",
                    $"#nullable enable\n{lowering.MarkupClass()}",
                    [.. lowering.Pieces()],
                    root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
                        .OfType<ClassDeclarationSyntax>().Where(c => IsPage(c, name)).Select(FullName).FirstOrDefault(),
                    null, default);
            }
            catch (JsxException e)
            {
                var span = source.Lines.GetLinePositionSpan(new TextSpan(e.Position, 0));
                return new(file.Path, name, id, null, null, [], null, e.Message, span);
            }
        }

        public Location Start => Location.Create(Path, default, default);

        public void AddTo(SourceProductionContext output)
        {
            if (Code is not null)
            {
                output.AddSource($"{Id}.g.cs", SourceText.From(Code, Encoding.UTF8));
                output.AddSource($"{Id}.Markup.g.cs", SourceText.From(Markup!, Encoding.UTF8));
            }
            else
            {
                output.ReportDiagnostic(Diagnostic.Create(InvalidMarkup, Location.Create(Path, default, ErrorSpan), Error));
            }
        }

        private static bool IsPage(ClassDeclarationSyntax type, string name) =>
            type.Identifier.Text == name.Substring(name.LastIndexOf('/') + 1)
            && type.Members.OfType<MethodDeclarationSyntax>().Any(m => m.Identifier.Text == "Page");

        private static string FullName(ClassDeclarationSyntax type) =>
            string.Join(".", type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString())
                .Append(type.Identifier.Text));
    }
}
