using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Norrsken.Glimt.Generator;

/// <summary>
/// Turns each .csjsx file into C#, and gives each page an entry that the browser and the server start it with.
/// </summary>
[Generator]
public sealed class GlimtGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor InvalidMarkup = Error("GLIMT001", "Invalid markup", "{0}");

    private static readonly DiagnosticDescriptor MissingPage = Error(
        "GLIMT002", "Missing page method", "The page needs a static class '{0}' with the method 'public static View Page({1} model)'");

    private static readonly DiagnosticDescriptor MissingJson = Error(
        "GLIMT003", "Missing JSON context",
        "The browser can't read '{0}'. Add [JsonSerializable(typeof({0}))] to a public JsonSerializerContext with [Transpile].");

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var project = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            options.GlobalOptions.TryGetValue("build_property.ProjectDir", out var directory) ? directory : "");
        var files = context.AdditionalTextsProvider
            .Where(static file => file.Path.EndsWith(".csjsx"))
            .Combine(project)
            .Select(static (input, cancellation) => SourceFile.Read(input.Left, input.Right, cancellation));
        context.RegisterSourceOutput(files, static (output, file) => file.AddTo(output));

        var models = context.SyntaxProvider.ForAttributeWithMetadataName(
            "Norrsken.PageAttribute",
            static (_, _) => true,
            static (syntax, _) => (
                Page: syntax.Attributes[0].ConstructorArguments[0].Value as string,
                Type: syntax.TargetSymbol.ToDisplayString()));
        var contexts = context.SyntaxProvider.ForAttributeWithMetadataName(
            "System.Text.Json.Serialization.JsonSerializableAttribute",
            static (_, _) => true,
            static (syntax, _) => syntax.Attributes
                .Select(a => a.ConstructorArguments[0].Value)
                .OfType<INamedTypeSymbol>()
                .Select(type => (
                    Type: type.ToDisplayString(),
                    TypeInfo: $"global::{syntax.TargetSymbol.ToDisplayString()}.Default.{type.Name}"))
                .ToImmutableArray());
        context.RegisterSourceOutput(
            files.Combine(models.Collect()).Combine(contexts.Collect()),
            static (output, input) =>
            {
                var ((file, models), contexts) = input;
                if (models.FirstOrDefault(m => $"Pages/{m.Page}" == file.Name) is { Page: not null } model)
                {
                    AddEntry(output, file, model.Type, contexts.SelectMany(c => c).FirstOrDefault(c => c.Type == model.Type).TypeInfo);
                }
            });

        var pages = files.Combine(models.Collect())
            .Select(static (input, _) => (input.Left.PageClass, Model: input.Right.FirstOrDefault(m => $"Pages/{m.Page}" == input.Left.Name).Type))
            .Where(static page => page is { PageClass: not null, Model: not null })
            .Select(static (page, _) => (page.PageClass!, page.Model))
            .Collect();
        context.RegisterSourceOutput(pages, static (output, pages) => AddServices(output, pages));
    }

    private static void AddEntry(SourceProductionContext output, SourceFile file, string model, string? typeInfo)
    {
        if (file.Code is null)
        {
            return;
        }

        var name = Path.GetFileName(file.Name);
        if (file.PageClass is null)
        {
            output.ReportDiagnostic(Diagnostic.Create(MissingPage, file.At(0), name, model));
            return;
        }

        if (typeInfo is null)
        {
            output.ReportDiagnostic(Diagnostic.Create(MissingJson, file.At(0), model));
            return;
        }

        // @norrsken/glimt finds the entry by its file name.
        output.AddSource($"{file.Id}.Entry.g.cs", $$"""
            #nullable enable
            namespace Norrsken.Glimt.Pages;

            [Metano.Annotations.Transpile, Metano.Annotations.EmitInFile("{{file.Id.ToLowerInvariant()}}")]
            public static class {{file.Id}}
            {
                [Metano.Annotations.Name("render")]
                public static global::Norrsken.Glimt.View Render(string json) =>
                    global::{{file.PageClass}}.Page(System.Text.Json.JsonSerializer.Deserialize(json, {{typeInfo}})!);
            }

            """);
    }

    /// <summary>Lets the app render its pages in .NET.</summary>
    private static void AddServices(SourceProductionContext output, ImmutableArray<(string PageClass, string Model)> pages) =>
        output.AddSource("GlimtServices.g.cs", $$"""
            #nullable enable
            namespace Microsoft.Extensions.DependencyInjection;

            internal static class GlimtServices
            {
                /// <summary>Renders the pages in .csjsx files in .NET instead of in V8.</summary>
                public static IServiceCollection AddGlimt(this IServiceCollection services) =>
                    services.Configure<global::Norrsken.NorrskenOptions>(options =>
                    {
            {{string.Join("\n", pages.Select(p => $"            options.RenderWith<global::{p.Model}>((model, language) => global::Norrsken.Glimt.Server.Document(language, () => global::{p.PageClass}.Page(model)));"))}}
                    });
            }

            """);

    private static DiagnosticDescriptor Error(string id, string title, string message) =>
        new(id, title, message, "Glimt", DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <summary>A .csjsx file, turned into C#.</summary>
    /// <param name="Path">Where the file is.</param>
    /// <param name="Name">The path from the project, without extension.</param>
    /// <param name="Id">The name as an identifier.</param>
    /// <param name="Code">The C#, or null when the markup is invalid.</param>
    /// <param name="Markup">The class that the C# calls in place of markup.</param>
    /// <param name="PageClass">The class with the same name as the file, if it has a Page method.</param>
    /// <param name="Error">What is wrong with the markup.</param>
    /// <param name="ErrorSpan">Where it is wrong.</param>
    private sealed record SourceFile(
        string Path, string Name, string Id, string? Code, string? Markup, string? PageClass, string? Error, LinePositionSpan ErrorSpan)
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
                var root = CSharpSyntaxTree.ParseText(lowering.Run(), cancellationToken: cancellation).GetCompilationUnitRoot(cancellation);
                var types = root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
                    .OfType<MemberDeclarationSyntax>()
                    .Where(m => m is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
                    .ToList();
                var code = new StringBuilder(root.ToFullString());
                foreach (var type in Enumerable.Reverse(types))
                {
                    code.Insert(type.SpanStart, "[Metano.Annotations.Transpile] ");
                }

                return new(
                    file.Path, name, id,
                    $"#nullable enable\n#line 1 \"{file.Path}\"\n{code}",
                    $"#nullable enable\n{lowering.MarkupClass()}",
                    types.OfType<ClassDeclarationSyntax>().Where(c => IsPage(c, name)).Select(FullName).FirstOrDefault(),
                    null, default);
            }
            catch (JsxException e)
            {
                var span = source.Lines.GetLinePositionSpan(new TextSpan(e.Position, 0));
                return new(file.Path, name, id, null, null, null, e.Message, span);
            }
        }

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

        public Location At(int line) =>
            Location.Create(Path, default, new(new(line, 0), new(line, 0)));

        private static bool IsPage(ClassDeclarationSyntax type, string name) =>
            type.Identifier.Text == name.Substring(name.LastIndexOf('/') + 1)
            && type.Members.OfType<MethodDeclarationSyntax>().Any(m => m.Identifier.Text == "Page");

        private static string FullName(ClassDeclarationSyntax type) =>
            string.Join(".", type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString())
                .Append(type.Identifier.Text));
    }
}
