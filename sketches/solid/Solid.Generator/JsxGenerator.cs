using System.IO;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Solid.Generator;

/// <summary>Turns each .csjsx file into C#. Everything but the markup is passed on as it is.</summary>
[Generator]
public sealed class JsxGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor Invalid = new(
        "SOLID001", "Invalid markup", "{0}", "Solid", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var files = context.AdditionalTextsProvider.Where(f => f.Path.EndsWith(".csjsx"));
        var isTsx = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            options.GlobalOptions.TryGetValue("build_property.SolidTarget", out var target) && target == "TypeScript");
        context.RegisterSourceOutput(files.Combine(isTsx), static (output, input) =>
        {
            var (file, isTsx) = input;
            var source = file.GetText(output.CancellationToken)!;
            try
            {
                var name = Path.GetFileNameWithoutExtension(file.Path);
                var lowering = isTsx
                    ? new TsxLowering(source.ToString(), $"{name}Markup")
                    : new JsxLowering(source.ToString());
                var code = $"#nullable enable\n#line 1 \"{file.Path}\"\n" + lowering.Run();
                output.AddSource(name + ".g.cs", SourceText.From(code, Encoding.UTF8));
            }
            catch (JsxException e)
            {
                var span = new TextSpan(e.Position, 0);
                output.ReportDiagnostic(Diagnostic.Create(
                    Invalid, Location.Create(file.Path, span, source.Lines.GetLinePositionSpan(span)), e.Message));
            }
        });
    }
}
