using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;

namespace Norrsken.Glimt.Generator;

/// <summary>
/// Writes the C# that makes HTML of a piece of markup on the server. The HTML must be exactly what SolidJS makes of the
/// same markup, or SolidJS can't take it over in the browser. The rules come from babel-plugin-jsx-dom-expressions.
/// </summary>
internal abstract class Node
{
    protected const string Server = "global::Norrsken.Glimt.Server";

    /// <summary>The markup as an expression of type View.</summary>
    public abstract string View();

    protected static string Literal(string text) => SymbolDisplay.FormatLiteral(text, true);

    // What \s means in JavaScript.
    protected static string CollapseSpace(string text) => Regex.Replace(text, @"[\t-\r\p{Z}\uFEFF]+", " ");
}

/// <summary>Text as it is written in the markup, with entities.</summary>
internal sealed class TextNode(string text) : Node
{
    public string Text { get; set; } = text;

    public string Decoded => WebUtility.HtmlDecode(CollapseSpace(Text));

    public override string View() => $"{Server}.Text({Literal(Decoded)})";
}

/// <summary>An argument of the piece.</summary>
/// <param name="index">Which argument.</param>
/// <param name="constant">The value, when it is a literal. SolidJS makes it part of the HTML.</param>
internal sealed class HoleNode(int index, string? constant) : Node
{
    public int Index => index;
    public string? Constant => constant;

    public override string View() => $"{Server}.Text(hole{index})";
}

internal sealed class FragmentNode : Node
{
    public List<Node> Children { get; } = [];

    public override string View() => Children.Count == 1
        ? Children[0].View()
        : $"{Server}.List({string.Join(", ", Children.Select(c => c.View()))})";
}

/// <param name="name">The tag.</param>
/// <param name="key">Which argument holds the key that SolidJS finds the element with, if it is outermost.</param>
internal sealed class ElementNode(string name, int? key) : Node
{
    private static readonly HashSet<string> Boolean =
    [
        "allowfullscreen", "async", "alpha", "autofocus", "autoplay", "checked", "controls", "default", "disabled",
        "formnovalidate", "hidden", "indeterminate", "inert", "ismap", "loop", "multiple", "muted", "nomodule", "novalidate",
        "open", "playsinline", "readonly", "required", "reversed", "seamless", "selected", "adauctionheaders", "browsingtopics",
        "credentialless", "defaultchecked", "defaultmuted", "defaultselected", "defer", "disablepictureinpicture",
        "disableremoteplayback", "preservespitch", "shadowrootclonable", "shadowrootcustomelementregistry",
        "shadowrootdelegatesfocus", "shadowrootserializable", "sharedstoragewritable",
    ];

    private static readonly HashSet<string> Svg =
    [
        "altGlyph", "altGlyphDef", "altGlyphItem", "animate", "animateColor", "animateMotion", "animateTransform", "circle",
        "clipPath", "color-profile", "cursor", "defs", "desc", "ellipse", "feBlend", "feColorMatrix", "feComponentTransfer",
        "feComposite", "feConvolveMatrix", "feDiffuseLighting", "feDisplacementMap", "feDistantLight", "feDropShadow",
        "feFlood", "feFuncA", "feFuncB", "feFuncG", "feFuncR", "feGaussianBlur", "feImage", "feMerge", "feMergeNode",
        "feMorphology", "feOffset", "fePointLight", "feSpecularLighting", "feSpotLight", "feTile", "feTurbulence", "filter",
        "font", "font-face", "font-face-format", "font-face-name", "font-face-src", "font-face-uri", "foreignObject", "g",
        "glyph", "glyphRef", "hkern", "image", "line", "linearGradient", "marker", "mask", "metadata", "missing-glyph", "mpath",
        "path", "pattern", "polygon", "polyline", "radialGradient", "rect", "set", "stop", "svg", "switch", "symbol", "text",
        "textPath", "tref", "tspan", "use", "view", "vkern",
    ];

    private static readonly HashSet<string> ChildProperties = ["innerHTML", "textContent", "innerText", "children"];

    private readonly StringBuilder _text = new();
    private readonly List<string> _parts = [];

    /// <summary>The attributes: their names, and a quoted value, a hole or nothing.</summary>
    public List<(string Name, object? Value)> Attributes { get; } = [];

    public List<Node> Children { get; } = [];

    public override string View()
    {
        if (Unsupported() is { } attribute)
        {
            return $"throw new global::System.NotSupportedException({Literal($"'{attribute}' in <{name}> can't be rendered in .NET yet.")})";
        }

        Write(_text, _parts);
        Flush(_text, _parts);
        return $"{Server}.Html(string.Concat(new string?[] {{ {string.Join(", ", _parts)} }}))";
    }

    private string? Unsupported() =>
        Attributes.Select(a => a.Name).FirstOrDefault(a =>
            a == "classList"
            || ChildProperties.Contains(a)
            || a.StartsWith("class:") || a.StartsWith("style:") || a.StartsWith("use:")
            || a.StartsWith("prop:") || a.StartsWith("attr:") || a.StartsWith("bool:"))
        ?? Children.OfType<ElementNode>().Select(c => c.Unsupported()).FirstOrDefault(a => a is not null);

    private void Write(StringBuilder text, List<string> parts)
    {
        text.Append('<').Append(name);
        if (key is { } index)
        {
            Add($"key{index}");
        }

        foreach (var (attribute, value) in Attributes)
        {
            WriteAttribute(attribute, value);
        }

        text.Append('>');
        if (JsxLowering.Void.Contains(name))
        {
            return;
        }

        var raw = name is "script" or "style";
        var markers = Children.Count(c => c is not TextNode { Text: var t } || t.Trim(' ').Length == 0 || t.Trim().Length > 0) > 1;
        foreach (var child in Children)
        {
            switch (child)
            {
                case TextNode node:
                    text.Append(raw ? node.Decoded : CollapseSpace(node.Text));
                    break;
                case HoleNode { Constant: { } constant }:
                    text.Append(raw ? constant : Escape(constant, '<', "&lt;"));
                    break;
                case ElementNode element:
                    element.Write(text, parts);
                    break;
                default:
                    var content = child is HoleNode hole ? $"hole{hole.Index}" : child.View();
                    text.Append(markers ? "<!--$-->" : "");
                    Add($"{Server}.{(raw ? "Raw" : "Content")}({content})");
                    text.Append(markers ? "<!--/-->" : "");
                    break;
            }
        }

        text.Append("</").Append(name).Append('>');

        void Add(string part)
        {
            Flush(text, parts);
            parts.Add(part);
        }

        void WriteAttribute(string attribute, object? value)
        {
            var html = attribute switch { "className" => "class", "htmlFor" => "for", _ => attribute };
            html = Svg.Contains(name) ? html : html.ToLowerInvariant();
            if (value is int hole)
            {
                if (attribute == "ref" || attribute.StartsWith("on"))
                {
                    return;
                }

                if (html == "style")
                {
                    text.Append(" style=\"");
                    Add($"{Server}.Style(hole{hole})");
                    text.Append('"');
                    return;
                }

                Add($"{Server}.{(Boolean.Contains(html) ? "Flag" : "Attribute")}({Literal(html)}, hole{hole})");
                return;
            }

            text.Append(' ').Append(html);
            var quoted = value is string s && !Boolean.Contains(html) ? WebUtility.HtmlDecode(s) : "";
            if (html is "style" or "class")
            {
                quoted = CollapseSpace(quoted);
                quoted = html == "style" ? quoted.Replace("; ", ";").Replace(": ", ":") : quoted;
            }

            if (quoted.Length > 0)
            {
                text.Append("=\"").Append(Escape(quoted, '"', "&quot;")).Append('"');
            }
        }
    }

    private static void Flush(StringBuilder text, List<string> parts)
    {
        if (text.Length > 0)
        {
            parts.Add(Literal(text.ToString()));
            text.Clear();
        }
    }

    private static string Escape(string text, char delimiter, string escaped) =>
        text.Replace("&", "&amp;").Replace(delimiter.ToString(), escaped);
}
