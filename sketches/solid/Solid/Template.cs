using System.Collections.Concurrent;
using System.Text;

namespace Solid;

/// <summary>Where a hole in a template sits. <paramref name="Attribute"/> is null when it is between tags.</summary>
public readonly record struct Hole(string? Attribute)
{
    /// <summary>The event name for a hole such as <c>onclick={...}</c>.</summary>
    public string? Event => Attribute?.StartsWith("on", StringComparison.Ordinal) == true ? Attribute[2..] : null;
}

/// <summary>
/// The fixed part of a view. It is parsed the first time and then reused, so only the holes cost anything per view.
/// </summary>
public sealed class Template
{
    private static readonly ConcurrentDictionary<string, Template> Cache = new();
    private static int _lastId;

    private Template(string[] literals)
    {
        Id = Interlocked.Increment(ref _lastId);
        (Html, Parts, Holes) = Parse(literals);
    }

    public int Id { get; }

    /// <summary>HTML for the browser, with <c>data-h0</c> or a pair of comments where hole 0 goes.</summary>
    public string Html { get; }

    public Hole[] Holes { get; }

    /// <summary>The text around the holes, for rendering to a string.</summary>
    internal string[] Parts { get; }

    internal static Template Get(List<string> literals) =>
        Cache.GetOrAdd(string.Join('\0', literals), static (_, l) => new([.. l]), literals);

    private static (string Html, string[] Parts, Hole[] Holes) Parse(string[] literals)
    {
        var html = new StringBuilder();
        var parts = new string[literals.Length];
        var holes = new Hole[literals.Length - 1];
        var inTag = false;
        var quote = '\0';

        for (var i = 0; i < literals.Length; i++)
        {
            var text = literals[i];
            var start = 0;
            if (i > 0 && holes[i - 1].Attribute is not null && quote != '\0')
            {
                if (text.Length == 0 || text[0] != quote)
                {
                    throw new FormatException("A hole must be the whole value of an attribute.");
                }

                (quote, start) = ('\0', 1);
            }

            foreach (var c in text.AsSpan(start))
            {
                if (quote != '\0')
                {
                    quote = c == quote ? '\0' : quote;
                }
                else if (inTag && c is '"' or '\'')
                {
                    quote = inTag ? c : quote;
                }
                else if (c is '<' or '>')
                {
                    inTag = c == '<';
                }
            }

            text = text[start..];
            if (i == holes.Length)
            {
                html.Append(text);
                parts[i] = text;
                break;
            }

            if (!inTag)
            {
                html.Append(text).Append($"<!--{i}--><!--/-->");
                parts[i] = text;
                continue;
            }

            var end = quote == '\0' ? text.Length : text.Length - 1;
            if (end == 0 || text[end - 1] != '=')
            {
                throw new FormatException("A hole inside a tag must be the whole value of an attribute.");
            }

            var nameStart = text.LastIndexOfAny([' ', '\n', '\t'], end - 1) + 1;
            holes[i] = new(text[nameStart..(end - 1)].ToLowerInvariant());
            parts[i] = text[..nameStart];
            html.Append(parts[i]).Append($"data-h{i}");
        }

        return (html.ToString(), parts, holes);
    }
}
