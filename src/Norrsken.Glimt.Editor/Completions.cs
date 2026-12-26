using System.ComponentModel;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Completion;
using Microsoft.CodeAnalysis.Text;
using Norrsken.Glimt.Generator;

namespace Norrsken.Glimt.Editor;

/// <summary>Something to write.</summary>
/// <param name="Label">What it is called in the list.</param>
/// <param name="Kind">What it is, by Roslyn's name for it.</param>
/// <param name="Text">What is written.</param>
/// <param name="After">What is written after the place where someone goes on writing.</param>
/// <param name="Detail">A short text beside it.</param>
/// <param name="Filter">What is compared with what someone has written.</param>
/// <param name="Sort">What the list is sorted by.</param>
/// <param name="IsLikely">Whether it is the one to start with.</param>
internal sealed record Suggestion(
    string Label, string Kind, string Text, string? After = null, string? Detail = null, string? Filter = null, string? Sort = null, bool IsLikely = false);

/// <param name="Span">What is replaced.</param>
/// <param name="Items">What to choose from.</param>
/// <param name="IsIncomplete">Whether there is more when someone has written more.</param>
/// <param name="IsNew">Whether someone may be writing a new name, so that nothing should be written for them.</param>
/// <param name="Html">The elements in the file, when they are what the suggestions are about.</param>
internal sealed record Suggestions(
    LinePositionSpan Span, IReadOnlyList<Suggestion> Items, bool IsIncomplete = false, bool IsNew = false, string? Html = null);

internal static class Completions
{
    /// <summary>As many as Microsoft's own server sends for C#.</summary>
    private const int Limit = 1000;

    // An editor shows one list at a time, and asks about what is in it while someone goes on writing.
    private static (Document Document, CompletionList List)? s_latest;

    public static async Task<Suggestions?> FindAsync(
        Page page, Document document, int position, char? typed, CancellationToken cancellation)
    {
        var part = page.PartAt(position);
        switch (part?.Kind)
        {
            case JsxPartKind.Content:
            case JsxPartKind.Tag when typed == '"':
                return null;
            case JsxPartKind.Text:
                var tag = page.Lowering.Parts.Last(p => p.Kind == JsxPartKind.Tag && p.Start < part.Start && part.End <= p.End);
                return IsElement(tag) ? Suggest([], html: true) : null;
            case JsxPartKind.ClosingTag:
                return part.Opening is { Name.Length: > 0 } opening && position <= part.NameSpan.End
                    ? Suggest([new(opening.Name, "Keyword", opening.Name + (page.Source[part.End - 1] == '>' ? "" : ">"))])
                    : null;
            case JsxPartKind.Tag when position <= part.NameSpan.End:
                return part.Name.Contains('.')
                    ? await CodeAsync(page, document, position, typed, cancellation)
                    : Suggest(await ComponentsAsync(page, document, part, cancellation), html: IsElement(part));
            case JsxPartKind.Tag when !IsElement(part):
                return Suggest(await ArgumentsAsync(page, document, part, cancellation));
            case JsxPartKind.Tag:
                return Suggest([], html: true);
            default:
                return await CodeAsync(page, document, position, typed, cancellation);
        }

        // A tag without a name can become either.
        static bool IsElement(JsxPart tag) => tag.Name.Length == 0 || !char.IsUpper(tag.Name[0]);

        Suggestions Suggest(IReadOnlyList<Suggestion> items, bool html = false)
        {
            var start = position;
            while (start > 0 && (char.IsLetterOrDigit(page.Source[start - 1]) || page.Source[start - 1] is '-' or '_' or ':'))
            {
                start--;
            }

            return new(page.Source.Lines.GetLinePositionSpan(TextSpan.FromBounds(start, position)), items, Html: html ? page.Html() : null);
        }
    }

    /// <summary>The components that can be used at a place: static methods that return a view.</summary>
    private static async Task<IReadOnlyList<Suggestion>> ComponentsAsync(
        Page page, Document document, JsxPart tag, CancellationToken cancellation)
    {
        var model = await document.GetSemanticModelAsync(cancellation);
        return [.. model!.LookupSymbols(page.NearCode(tag.Start)).OfType<IMethodSymbol>()
            .Where(m => IsComponent(m) && m.Name != "Page")
            .Select(m => new Suggestion(m.Name, "Class", m.Name, Detail: m.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)))
            .DistinctBy(s => s.Label)];

        static bool IsComponent(IMethodSymbol method) =>
            method is { IsStatic: true, IsGenericMethod: false, ReturnType: { Name: "View", ContainingNamespace.Name: "Glimt" } }
            && char.IsUpper(method.Name[0])
            && !method.GetAttributes().Any(a => a.AttributeClass?.Name == nameof(EditorBrowsableAttribute));
    }

    /// <summary>The parameters of a component that aren't given yet.</summary>
    private static async Task<IReadOnlyList<Suggestion>> ArgumentsAsync(
        Page page, Document document, JsxPart tag, CancellationToken cancellation)
    {
        var symbols = await Symbols.CandidatesAsync(page, document, tag.NameSpan.End, cancellation);
        return [.. symbols.OfType<IMethodSymbol>().SelectMany(m => m.Parameters)
            .Where(p => p.Name != "children" && !tag.Attributes.Contains(p.Name)).DistinctBy(p => p.Name)
            .Select(p =>
            {
                var (before, after) = p.Type.SpecialType switch
                {
                    SpecialType.System_Boolean => ("", null),
                    SpecialType.System_String => ("=\"", "\""),
                    _ => ("={", "}"),
                };
                return new Suggestion(
                    p.Name, "Parameter", p.Name + before, after, p.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));
            })];
    }

    private static async Task<Suggestions?> CodeAsync(
        Page page, Document document, int position, char? typed, CancellationToken cancellation)
    {
        if (page.ToCode(position) is not { } place || CompletionService.GetService(document) is not { } service)
        {
            return null;
        }

        var trigger = typed is { } character ? CompletionTrigger.CreateInsertionTrigger(character) : CompletionTrigger.Invoke;
        if (typed is not null && !service.ShouldTriggerCompletion(page.Code, place, trigger))
        {
            return null;
        }

        // The service makes do with what is compiled already, which at first is nothing.
        await document.GetSemanticModelAsync(cancellation);
        var list = await service.GetCompletionsAsync(document, place, trigger, cancellationToken: cancellation);
        s_latest = (document, list);
        if (page.ToSource(list.Span) is not { } span)
        {
            return null;
        }

        var written = page.Code.ToString(TextSpan.FromBounds(list.Span.Start, place));
        // The rest do more than write a name.
        var found = list.ItemsList.Where(i => !i.IsComplexTextEdit && i.Span == list.Span).ToList();
        var isIncomplete = found.Count > Limit;
        if (isIncomplete)
        {
            // What is near comes first, and there are many more types than anything else.
            found = [.. found.Where(i => HasLetters(i.FilterText, written))
                .OrderByDescending(i => i.Rules.MatchPriority).ThenBy(i => i.Tags.Any(IsType)).ThenBy(i => i.SortText, StringComparer.Ordinal)
                .Take(Limit)];
        }

        var items = new List<Suggestion>(found.Count);
        foreach (var item in found)
        {
            var change = await service.GetChangeAsync(document, item, cancellationToken: cancellation);
            if (change.TextChange is { NewText: { } text } && change.TextChange.Span == list.Span)
            {
                items.Add(new(
                    Label(item), item.Tags.FirstOrDefault() ?? "", text, Detail: item.InlineDescription, Filter: item.FilterText,
                    Sort: item.SortText, IsLikely: item.Rules.MatchPriority >= MatchPriority.Preselect));
            }
        }

        return new(page.Source.Lines.GetLinePositionSpan(span), items, isIncomplete, list.SuggestionModeItem is not null);
    }

    /// <summary>What a suggestion from the latest list is about.</summary>
    public static async Task<string?> DescribeAsync(string label, CancellationToken cancellation) =>
        s_latest is var (document, list) && list.ItemsList.FirstOrDefault(i => Label(i) == label) is { } item
            ? (await CompletionService.GetService(document)!.GetDescriptionAsync(document, item, cancellation))?.Text
            : null;

    private static string Label(CompletionItem item) => item.DisplayTextPrefix + item.DisplayText + item.DisplayTextSuffix;

    private static bool IsType(string tag) => tag is "Class" or "Structure" or "Interface" or "Enum" or "Delegate" or "Namespace";

    /// <summary>Whether a text has the letters of another in the same order, which is how editors compare them.</summary>
    private static bool HasLetters(string text, string letters)
    {
        var found = 0;
        foreach (var c in text)
        {
            found += found < letters.Length && char.ToUpperInvariant(c) == char.ToUpperInvariant(letters[found]) ? 1 : 0;
        }

        return found == letters.Length;
    }
}
