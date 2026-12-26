using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;

namespace Norrsken.Glimt.Generator;

/// <summary>
/// A piece of markup, as the C# that writes it as HTML and as the JavaScript that makes elements of it.
/// client/glimt.js describes how the browser finds the holes.
/// </summary>
internal sealed class Piece
{
    private readonly IReadOnlyList<Node> _nodes;
    private readonly bool _isElement;
    private readonly StringBuilder _html = new();
    private readonly StringBuilder _pending = new();
    private readonly StringBuilder _server = new();
    private readonly List<string> _bindings = [];

    public Piece(Node node)
    {
        _isElement = node is ElementNode;
        _nodes = node is FragmentNode fragment ? fragment.Children : [node];
        Nodes(_nodes, [], alone: false);
        Flush();
    }

    /// <summary>An expression of type Template.</summary>
    public string Server() => $"new({(_isElement ? "true" : "false")}, static (output, holes) => {{ {_server}}})";

    /// <summary>An expression in JavaScript that makes a template: the HTML, and how the holes are used.</summary>
    public string Browser()
    {
        var isSvg = _nodes.OfType<ElementNode>().Any(e => e.Name != "svg" && ElementNode.Svg.Contains(e.Name));
        var use = _isElement ? isSvg ? ", true, true" : ", true" : isSvg ? ", false, true" : "";
        return $"$.template({Js.String(_html.ToString())}, [{string.Join(", ", _bindings)}]{use})";
    }

    /// <param name="nodes">What to write.</param>
    /// <param name="parent">The way to the parent.</param>
    /// <param name="alone">Whether a single hole can do without marks, because it is all that is in its element.</param>
    private void Nodes(IReadOnlyList<Node> nodes, int[] parent, bool alone)
    {
        for (var i = 0; i < nodes.Count; i++)
        {
            int[] path = [.. parent, i];
            switch (nodes[i])
            {
                case TextNode text:
                    Both(CollapseSpace(text.Text));
                    break;
                case HoleNode hole when alone && nodes.Count == 1:
                    Bind(parent, "content", hole.Index);
                    Code($"output.Hole(holes[{hole.Index}], false);");
                    break;
                case HoleNode hole:
                    Bind(path, "hole", hole.Index);
                    _html.Append("<!--$--><!--/-->");
                    Code($"output.Hole(holes[{hole.Index}], true);");
                    break;
                case ElementNode element:
                    Element(element, path);
                    break;
            }
        }
    }

    private void Element(ElementNode element, int[] path)
    {
        var name = element.Name;
        Both("<" + name);
        foreach (var (attribute, value) in element.Attributes.Where(a => a.Name != "innerHTML"))
        {
            Attribute(element, attribute, value, path);
        }

        Class(element, path);
        Both(">");
        if (JsxLowering.Void.Contains(name))
        {
            return;
        }

        var inner = element.Attributes.FirstOrDefault(a => a.Name == "innerHTML").Value;
        if (inner is int html)
        {
            Bind(path, "html", html);
            Code($"output.Raw(holes[{html}]());");
        }
        else if (inner is string quoted)
        {
            Both(WebUtility.HtmlDecode(quoted));
        }
        else if (name is "script" or "style" && element.Children.Count == 1 && element.Children[0] is HoleNode raw)
        {
            Bind(path, "content", raw.Index);
            Code($"output.Raw(holes[{raw.Index}]());");
        }
        else if (name == "textarea" && element.Children.Count == 1 && element.Children[0] is HoleNode field)
        {
            // What the user has written isn't changed by changing the text in the element.
            Bind(path, "property", field.Index, "value");
            Code($"output.Hole(holes[{field.Index}], false);");
        }
        else
        {
            Nodes(element.Children, path, alone: true);
        }

        Both($"</{name}>");
        // The options must be there before one is chosen.
        if (name == "select" && element.Attributes.FirstOrDefault(a => a.Name == "value").Value is int chosen)
        {
            Bind(path, "property", chosen, "value");
        }
    }

    private void Attribute(ElementNode element, string attribute, object? value, int[] path)
    {
        if (attribute == ElementNode.Spread)
        {
            Bind(path, "spread", (int)value!);
            Code($"output.Spread(holes[{value}]());");
            return;
        }

        var name = element.AttributeName(attribute);
        var isFlag = ElementNode.Boolean.Contains(name);
        if (value is not int hole)
        {
            var quoted = value is string text && !isFlag ? WebUtility.HtmlDecode(text) : "";
            Both(quoted.Length > 0 ? $" {name}=\"{Escape(quoted)}\"" : $" {name}");
            return;
        }

        if (attribute.StartsWith("on"))
        {
            Bind(path, "on", hole, attribute.Substring(2).ToLowerInvariant());
            return;
        }

        if (element.Name == "select" && name == "value")
        {
            return;
        }

        var isProperty = element.Name == "input" && name is "value" or "checked" || name is "selected" or "muted";
        Bind(path, isProperty ? "property" : isFlag ? "flag" : "attribute", hole, name);
        Code($"output.{(isFlag ? "Flag" : "Attribute")}({Literal(name)}, holes[{hole}]());");
    }

    private void Class(ElementNode element, int[] path)
    {
        if (element.Classes.Count == 0)
        {
            if (element.Class is not null)
            {
                Attribute(element, "class", element.Class is string s ? CollapseSpace(s).Trim() : element.Class, path);
            }

            return;
        }

        var parts = element.Classes.Select(c => (c.Hole, Name: (string?)c.Name)).ToList();
        if (element.Class is not null)
        {
            parts.Insert(0, element.Class is int hole ? (hole, null) : (-1, CollapseSpace(WebUtility.HtmlDecode((string)element.Class)).Trim()));
        }

        _bindings.Add($"[[{string.Join(",", path)}],\"class\",[{string.Join(",", parts.Select(p => p.Hole))}],"
            + $"[{string.Join(",", parts.Select(p => p.Name is null ? "null" : Js.String(p.Name)))}]]");
        Code($"output.Classes({string.Join(", ", parts.Select(p =>
            p.Hole < 0 ? Literal(p.Name!) : p.Name is null ? $"holes[{p.Hole}]()" : $"holes[{p.Hole}]() is true ? {Literal(p.Name)} : null"))});");
    }

    private void Bind(int[] path, string kind, int hole, string? name = null) =>
        _bindings.Add($"[[{string.Join(",", path)}],\"{kind}\",{hole}{(name is null ? "" : $",{Js.String(name)}")}]");

    private void Both(string html)
    {
        _html.Append(html);
        _pending.Append(html);
    }

    private void Code(string code)
    {
        Flush();
        _server.Append(code).Append(' ');
    }

    private void Flush()
    {
        if (_pending.Length > 0)
        {
            var html = Literal(_pending.ToString());
            _pending.Clear();
            _server.Append($"output.Html({html}); ");
        }
    }

    private static string Literal(string text) => SymbolDisplay.FormatLiteral(text, true);

    private static string CollapseSpace(string text) => Regex.Replace(text, @"\s+", " ");

    private static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace("\"", "&quot;");
}

internal abstract class Node;

/// <summary>Text as it is written in the markup, with entities.</summary>
internal sealed class TextNode(string text) : Node
{
    public string Text { get; set; } = text;
}

internal sealed class HoleNode(int index) : Node
{
    public int Index => index;
}

internal sealed class FragmentNode : Node
{
    public List<Node> Children { get; } = [];
}

internal sealed class ElementNode(string name) : Node
{
    /// <summary>What {...attributes} is called among the attributes.</summary>
    public const string Spread = "...";

    /// <summary>Attributes that are either there or not.</summary>
    internal static readonly HashSet<string> Boolean =
    [
        "allowfullscreen", "async", "alpha", "autofocus", "autoplay", "checked", "controls", "default", "disabled",
        "formnovalidate", "hidden", "indeterminate", "inert", "ismap", "loop", "multiple", "muted", "nomodule", "novalidate",
        "open", "playsinline", "readonly", "required", "reversed", "seamless", "selected", "adauctionheaders", "browsingtopics",
        "credentialless", "defaultchecked", "defaultmuted", "defaultselected", "defer", "disablepictureinpicture",
        "disableremoteplayback", "preservespitch", "shadowrootclonable", "shadowrootcustomelementregistry",
        "shadowrootdelegatesfocus", "shadowrootserializable", "sharedstoragewritable",
    ];

    internal static readonly HashSet<string> Svg =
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

    public string Name => name;

    /// <summary>The attributes: their names, and a quoted value, a hole or nothing.</summary>
    public List<(string Name, object? Value)> Attributes { get; } = [];

    /// <summary>The class attribute: a quoted value, a hole or nothing.</summary>
    public object? Class { get; set; }

    /// <summary>The names in class:name, and the holes that tell when they apply.</summary>
    public List<(string Name, int Hole)> Classes { get; } = [];

    public List<Node> Children { get; } = [];

    /// <summary>What to use in place of an attribute that doesn't work, if it is one.</summary>
    public static string? Problem(string attribute) => attribute switch
    {
        "className" or "classList" => $"Use class or class:name={{condition}} instead of {attribute}.",
        "htmlFor" => "Use for instead of htmlFor.",
        "textContent" or "innerText" or "children" => $"Write the content between the tags instead of in {attribute}.",
        "ref" => "ref isn't supported.",
        _ when attribute.StartsWith("style:") => $"Use style={{\"...\"}} instead of {attribute}.",
        _ when attribute.StartsWith("use:") || attribute.StartsWith("attr:") || attribute.StartsWith("bool:")
            || attribute.StartsWith("prop:") || attribute.StartsWith("on:") => $"{attribute} isn't supported.",
        _ => null,
    };

    /// <summary>What is wrong with the content, if something is.</summary>
    public string? ContentProblem()
    {
        if (Children.Count > 0 && Attributes.Any(a => a.Name == "innerHTML"))
        {
            return $"<{name}> can't have both innerHTML and content.";
        }

        // Marks around a hole would be shown as text in these.
        if (name is "textarea" or "title" or "script" or "style" && Children.Count > 1 && Children.Any(c => c is not TextNode))
        {
            return $"<{name}> can only have a text or a single value in it. Use {{$\"...\"}} to put them together.";
        }

        if (name == "textarea" && Attributes.Any(a => a.Name == "value"))
        {
            return "Write the value of <textarea> between the tags.";
        }

        // Browsers add <tbody> themselves, and then the elements aren't where they are expected.
        return name == "table" && Children.OfType<ElementNode>().Any(c => c.Name == "tr") ? "Put <tr> in <tbody>." : null;
    }

    public string AttributeName(string attribute) => Svg.Contains(name) ? attribute : attribute.ToLowerInvariant();
}
