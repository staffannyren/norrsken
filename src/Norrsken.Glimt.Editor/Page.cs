using Microsoft.CodeAnalysis.Text;
using Norrsken.Glimt.Generator;

namespace Norrsken.Glimt.Editor;

/// <summary>A .csjsx file and the C# that it is turned into, and what is where in one and the other.</summary>
internal sealed class Page
{
    // The same as the generator adds, so that warnings about null are the same.
    private const string Start = "#nullable enable\n";

    private readonly IReadOnlyList<(int Start, int Source, int Length)> _copies;

    /// <param name="path">Where the file is.</param>
    /// <param name="className">A name for the class with its markup, unique in the project.</param>
    /// <param name="source">What is in it.</param>
    public Page(string path, string className, SourceText source)
    {
        Path = path;
        Source = source;
        Lowering = new JsxLowering(source.ToString(), className, keepsEmptyHoles: true);
        var code = new MappedText().Add(Start).Add(Lowering.Run());
        _copies = code.Copies;
        Code = SourceText.From(code.ToString());
        Markup = SourceText.From(Start + Lowering.MarkupClass());
    }

    public string Path { get; }

    /// <summary>What the file with the C# is called.</summary>
    public string CodePath => Path + ".g.cs";

    public SourceText Source { get; }

    public SourceText Code { get; }

    /// <summary>The class that the C# calls in place of markup.</summary>
    public SourceText Markup { get; }

    public JsxLowering Lowering { get; }

    /// <summary>The innermost part of the markup at a place, or null in the C# around markup.</summary>
    public JsxPart? PartAt(int position) => Lowering.Parts.LastOrDefault(p => p.Kind switch
    {
        // A tag that isn't finished goes on for as long as someone writes in it.
        JsxPartKind.Tag or JsxPartKind.ClosingTag =>
            p.Start < position && (position < p.End || position == p.End && Source[p.End - 1] != '>'),
        _ => p.Start <= position && position <= p.End,
    });

    /// <summary>The place in the C#, or null if what is there isn't C#.</summary>
    public int? ToCode(int position)
    {
        // The name in a closing tag stands for the one in the tag that it closes.
        if (PartAt(position) is { Kind: JsxPartKind.ClosingTag, Opening: { } opening } closing)
        {
            position = opening.NameSpan.Start + Math.Clamp(position - closing.NameSpan.Start, 0, opening.Name.Length);
        }

        // Between two copies the first is what someone has just written.
        return _copies.Where(c => c.Source <= position && position <= c.Source + c.Length)
            .OrderBy(c => c.Source).Select(c => (int?)(c.Start + position - c.Source)).FirstOrDefault();
    }

    /// <summary>A place in the C# with the same names in scope.</summary>
    public int NearCode(int position)
    {
        var (start, source, length) = _copies.Where(c => c.Source <= position).MaxBy(c => c.Source);
        return start + Math.Min(position - source, length);
    }

    /// <summary>The same span in the .csjsx file, or null if some of it isn't there.</summary>
    public TextSpan? ToSource(TextSpan code) =>
        ToSource(code.Start) is { } start && ToSource(code.End) is { } end && start <= end ? TextSpan.FromBounds(start, end) : null;

    private int? ToSource(int code) =>
        _copies.Where(c => c.Start <= code && code <= c.Start + c.Length).Select(c => (int?)(c.Source + code - c.Start)).LastOrDefault();

    /// <summary>The first part of a span that is in the .csjsx file.</summary>
    public TextSpan? FirstInSource(TextSpan code)
    {
        foreach (var (start, source, length) in _copies)
        {
            var from = Math.Max(start, code.Start);
            var to = Math.Min(start + length, code.End);
            if (from <= to)
            {
                return new(source + from - start, to - from);
            }
        }

        return null;
    }

    /// <summary>
    /// The elements as HTML with everything else blank, at the same places. An editor that knows HTML can be asked about it.
    /// </summary>
    public string Html()
    {
        var html = Source.ToString().ToCharArray();
        Blank(0, html.Length);
        foreach (var part in Lowering.Parts)
        {
            if (part.Kind is JsxPartKind.Tag or JsxPartKind.ClosingTag && part.Name.Length > 0 && !char.IsUpper(part.Name[0]))
            {
                Source.CopyTo(part.Start, html, part.Start, part.End - part.Start);
            }
            else if (part is { Kind: JsxPartKind.Tag, Name: "" } && (part.End == part.Start + 1 || Source[part.Start + 1] != '>'))
            {
                // Its name is about to be written.
                html[part.Start] = '<';
            }
            else if (part.Kind == JsxPartKind.Hole)
            {
                Blank(part.Start - 1, Math.Min(part.End + 1, html.Length));
                if (part.Start > 1 && html[part.Start - 2] == '=')
                {
                    html[part.Start - 1] = '"';
                    html[Math.Min(part.End, html.Length - 1)] = '"';
                }
            }
        }

        return new(html);

        void Blank(int start, int end)
        {
            for (var i = start; i < end; i++)
            {
                html[i] = html[i] is '\r' or '\n' ? html[i] : ' ';
            }
        }
    }
}
