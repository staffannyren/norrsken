using System.Collections.Generic;
using Microsoft.CodeAnalysis.Text;

namespace Norrsken.Glimt.Generator;

internal enum JsxPartKind
{
    /// <summary>From the less-than sign to the greater-than sign.</summary>
    Tag,

    /// <summary>What is between two tags.</summary>
    Content,

    /// <summary>The C# between two braces.</summary>
    Hole,

    /// <summary>The value between two quotes.</summary>
    Text,

    ClosingTag,
}

/// <summary>A part of a .csjsx file, for an editor that needs to know what is where. Parts can be in each other.</summary>
/// <param name="kind">What it is.</param>
/// <param name="start">Where it starts.</param>
/// <param name="name">The name of the element or component, or nothing for a fragment and a hole.</param>
internal sealed class JsxPart(JsxPartKind kind, int start, string name = "")
{
    public JsxPartKind Kind => kind;

    public int Start { get; } = start;

    public int End { get; set; } = start;

    public string Name => name;

    /// <summary>The attributes in a tag, by name.</summary>
    public List<string> Attributes { get; } = [];

    /// <summary>The tag that a closing tag closes.</summary>
    public JsxPart? Opening { get; set; }

    /// <summary>The tag that closes a tag, if it has one.</summary>
    public JsxPart? Closing { get; set; }

    /// <summary>Where the name is, in a tag of either kind.</summary>
    public TextSpan NameSpan => new(Start + (kind == JsxPartKind.ClosingTag ? 2 : 1), name.Length);
}
