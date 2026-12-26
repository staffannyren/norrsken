using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.QuickInfo;
using Microsoft.CodeAnalysis.Rename;
using Microsoft.CodeAnalysis.Text;
using Norrsken.Glimt.Generator;

namespace Norrsken.Glimt.Editor;

internal sealed record Place(string Path, LinePositionSpan Span);

/// <param name="Path">The file.</param>
/// <param name="Span">What to replace.</param>
/// <param name="Text">What to replace it with.</param>
internal sealed record Edit(string Path, LinePositionSpan Span, string Text);

/// <summary>Where someone is in a file.</summary>
/// <param name="Document">The file, or the C# that a .csjsx file is turned into.</param>
/// <param name="Place">Where that is in the C#, or null when it isn't in C#.</param>
/// <param name="Source">What the file has in it.</param>
/// <param name="Position">Where that is in the file.</param>
internal sealed record Spot(Document Document, int? Place, SourceText Source, int Position)
{
    public static async Task<Spot> InCodeAsync(Document document, LinePosition line, CancellationToken cancellation)
    {
        var source = await document.GetTextAsync(cancellation);
        var position = source.Lines.GetPosition(line);
        return new(document, position, source, position);
    }

    public async Task<ISymbol?> FindAsync(CancellationToken cancellation) =>
        Place is { } place ? await SymbolFinder.FindSymbolAtPositionAsync(Document, place, cancellation) : null;
}

/// <summary>What a name stands for, and where it is used.</summary>
internal static class Symbols
{
    /// <summary>What the name before or at a place can stand for. A call that isn't finished can be about several methods.</summary>
    public static async Task<IReadOnlyList<ISymbol>> CandidatesAsync(
        Page page, Document document, int position, CancellationToken cancellation)
    {
        if (page.ToCode(position) is not { } place)
        {
            return [];
        }

        var model = (await document.GetSemanticModelAsync(cancellation))!;
        var root = await model.SyntaxTree.GetRootAsync(cancellation);
        var symbol = model.GetSymbolInfo(root.FindToken(Math.Max(place - 1, 0)).Parent!, cancellation);
        return symbol.Symbol is null ? symbol.CandidateSymbols : [symbol.Symbol];
    }

    /// <summary>The declaration of what is at a place, and what is written about it.</summary>
    public static async Task<object?> DescribeAsync(Page page, Document document, int position, CancellationToken cancellation)
    {
        if (page.ToCode(position) is not { } place
            || await QuickInfoService.GetService(document)!.GetQuickInfoAsync(document, place, cancellation) is not { } info)
        {
            return null;
        }

        return new
        {
            Code = info.Sections.FirstOrDefault(s => s.Kind == QuickInfoSectionKinds.Description)?.Text,
            Text = string.Join("\n\n", info.Sections
                .Where(s => s.Kind is QuickInfoSectionKinds.DocumentationComments or QuickInfoSectionKinds.Exception).Select(s => s.Text)),
        };
    }

    public static async Task<IReadOnlyList<Place>> DefinitionAsync(Pages pages, Spot spot, CancellationToken cancellation)
    {
        if (await spot.FindAsync(cancellation) is not { } symbol)
        {
            return [];
        }

        // A project that is loaded too has the source of what is used from it.
        symbol = await SymbolFinder.FindSourceDefinitionAsync(symbol, pages.Solution, cancellation) ?? symbol;
        return Places(pages, symbol.Locations);
    }

    public static async Task<IReadOnlyList<Place>> ReferencesAsync(Pages pages, Spot spot, CancellationToken cancellation)
    {
        if (await spot.FindAsync(cancellation) is not { } symbol)
        {
            return [];
        }

        var found = await SymbolFinder.FindReferencesAsync(symbol, pages.Solution, cancellation);
        return Places(pages, found.SelectMany(f => f.Definition.Locations.Concat(f.Locations.Select(l => l.Location))));
    }

    private static IReadOnlyList<Place> Places(Pages pages, IEnumerable<Location> locations)
    {
        var places = new List<Place>();
        foreach (var location in locations)
        {
            if (location.SourceTree is not { FilePath: var path } tree)
            {
                continue;
            }

            if (pages.FromCode(path) is { } page)
            {
                if (page.ToSource(location.SourceSpan) is { } span)
                {
                    places.Add(new(page.Path, page.Source.Lines.GetLinePositionSpan(span)));
                }
            }
            else if (Path.IsPathRooted(path))
            {
                places.Add(new(path, tree.GetText().Lines.GetLinePositionSpan(location.SourceSpan)));
            }
        }

        return [.. places.Distinct()];
    }

    /// <summary>Where the name at a place is, or null when it can't be changed or no .csjsx file has it.</summary>
    public static async Task<LinePositionSpan?> NameAsync(Pages pages, Spot spot, CancellationToken cancellation)
    {
        if (await spot.FindAsync(cancellation) is not { } symbol || !symbol.Locations.Any(l => l.IsInSource)
            || !(await ReferencesAsync(pages, spot, cancellation)).Any(p => pages.Find(p.Path) is not null))
        {
            return null;
        }

        var start = spot.Position;
        var end = spot.Position;
        while (start > 0 && SyntaxFacts.IsIdentifierPartCharacter(spot.Source[start - 1]))
        {
            start--;
        }

        while (end < spot.Source.Length && SyntaxFacts.IsIdentifierPartCharacter(spot.Source[end]))
        {
            end++;
        }

        return end > start ? spot.Source.Lines.GetLinePositionSpan(TextSpan.FromBounds(start, end)) : null;
    }

    public static async Task<IReadOnlyList<Edit>> RenameAsync(Pages pages, Spot spot, string name, CancellationToken cancellation)
    {
        if (await spot.FindAsync(cancellation) is not { } symbol)
        {
            return [];
        }

        var before = pages.Solution;
        var after = await Renamer.RenameSymbolAsync(before, symbol, new SymbolRenameOptions(), name, cancellation);
        var edits = new List<Edit>();
        foreach (var id in after.GetChanges(before).GetProjectChanges().SelectMany(p => p.GetChangedDocuments()))
        {
            var document2 = before.GetDocument(id)!;
            var text = await document2.GetTextAsync(cancellation);
            foreach (var change in await after.GetDocument(id)!.GetTextChangesAsync(document2, cancellation))
            {
                edits.AddRange(pages.FromCode(document2.FilePath!) is { } changed
                    ? InPage(changed, change)
                    : [new(document2.FilePath!, text.Lines.GetLinePositionSpan(change.Span), change.NewText!)]);
            }
        }

        // A file can be in several projects.
        return [.. edits.Distinct()];
    }

    private static IEnumerable<Edit> InPage(Page page, TextChange change)
    {
        var span = page.ToSource(change.Span)
            ?? throw new InvalidOperationException($"{page.Path} can't be changed, since '{change.NewText}' is needed where there is no code.");
        yield return new(page.Path, page.Source.Lines.GetLinePositionSpan(span), change.NewText!);

        // The closing tag isn't in the C#, and has to change in the same way.
        if (page.Lowering.Parts.FirstOrDefault(p => p.Kind == JsxPartKind.Tag && p.NameSpan.Contains(span)) is { Closing.NameSpan: var closing } tag
            && closing.Length == tag.NameSpan.Length)
        {
            yield return new(page.Path, page.Source.Lines.GetLinePositionSpan(new(closing.Start + span.Start - tag.NameSpan.Start, span.Length)), change.NewText!);
        }
    }
}
