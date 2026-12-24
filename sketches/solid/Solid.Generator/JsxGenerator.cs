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
        context.RegisterSourceOutput(files, static (output, file) =>
        {
            var source = file.GetText(output.CancellationToken)!;
            try
            {
                var code = $"#nullable enable\n#line 1 \"{file.Path}\"\n" + new JsxLowering(source.ToString()).Run();
                output.AddSource(Path.GetFileNameWithoutExtension(file.Path) + ".g.cs", SourceText.From(code, Encoding.UTF8));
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
