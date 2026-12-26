using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Norrsken.Glimt.Generator;

namespace Norrsken.Glimt.Editor;

/// <summary>Something that is wrong, as the build will say it.</summary>
internal sealed record Problem(LinePositionSpan Span, string Id, string Message, bool IsError);

internal static class Problems
{
    public static async Task<IReadOnlyList<Problem>> FindAsync(Pages pages, Page page, Document document, CancellationToken cancellation)
    {
        var problems = page.Lowering.Errors.Select(e => Problem(page, e.Span, "GLIMT001", e.Message)).ToList();
        var model = (await document.GetSemanticModelAsync(cancellation))!;
        var root = await model.SyntaxTree.GetRootAsync(cancellation);
        foreach (var diagnostic in model.GetDiagnostics(cancellationToken: cancellation).Where(d => d.Severity >= DiagnosticSeverity.Warning))
        {
            var span = diagnostic.Location.SourceSpan;
            // What is wrong with the code around a hole is about the hole.
            var place = page.ToSource(span) ?? page.FirstInSource(span)
                ?? root.FindNode(span).AncestorsAndSelf().Select(n => page.FirstInSource(n.Span)).FirstOrDefault(s => s is not null);
            if (place is { } source && !IsEmptyHole(page, source))
            {
                problems.Add(Problem(page, source, diagnostic.Id, diagnostic.GetMessage(), diagnostic.Severity == DiagnosticSeverity.Error));
            }
        }

        // The generator has nothing to say either before the rest is right.
        if (!problems.Any(p => p.IsError))
        {
            problems.AddRange(InBrowser(pages, page, document.Project.Id, model));
        }

        return [.. problems.Distinct()];
    }

    private static Problem Problem(Page page, TextSpan span, string id, string message, bool isError = true) =>
        new(page.Source.Lines.GetLinePositionSpan(span), id, message, isError);

    /// <summary>Whether nothing is written in a hole yet. The markup has an error about that if it is one.</summary>
    private static bool IsEmptyHole(Page page, TextSpan span) =>
        page.Lowering.Parts.Any(p => p.Kind == JsxPartKind.Hole && p.Start <= span.Start && span.End <= p.End
            && page.Source.ToString(TextSpan.FromBounds(p.Start, p.End)).All(c => char.IsWhiteSpace(c) || c == '.'));

    /// <summary>What can't be in a page, since it can't be JavaScript.</summary>
    private static IReadOnlyList<Problem> InBrowser(Pages pages, Page page, ProjectId project, SemanticModel model)
    {
        var problems = new List<Problem>();
        var translator = new Translator(
            model.Compilation,
            pages.InProject(project).SelectMany(p => p.Lowering.Pieces()).ToDictionary(p => p.Key, p => p.Value),
            (location, message) =>
            {
                if (location.SourceTree == model.SyntaxTree && page.FirstInSource(location.SourceSpan) is { } start)
                {
                    problems.Add(Problem(page, page.ToSource(location.SourceSpan) ?? start, "GLIMT003", message));
                }
            });
        foreach (var method in model.SyntaxTree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            // Everything that a component uses is translated together with it.
            if (model.GetDeclaredSymbol(method) is IMethodSymbol { IsStatic: true, IsGenericMethod: false, ReturnType.Name: "View" } component)
            {
                translator.Single(component);
            }
        }

        return problems;
    }
}
