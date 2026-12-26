using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Norrsken.Glimt.Generator;

/// <summary>Something that is wrong with the markup, and where.</summary>
internal sealed record JsxError(string Message, TextSpan Span);

/// <summary>
/// Turns C# with markup into C#. Each piece of markup becomes a call with a template and a lambda for each hole. Lines stay
/// the same, so that errors point at the right line in the original file.
/// <para>
/// Something that is wrong or isn't written yet is an error, and the rest is read as if it was right. An editor needs that,
/// and a build can show all errors at once.
/// </para>
/// </summary>
/// <param name="source">The contents of a .csjsx file.</param>
/// <param name="className">A name for the class with the methods, unique in the project.</param>
/// <param name="keepsEmptyHoles">
/// Whether a hole with nothing in it is in the C# too. An editor needs a place to ask about when someone is about to write there.
/// </param>
internal sealed class JsxLowering(string source, string className, bool keepsEmptyHoles = false)
{
    /// <summary>What an empty hole is in the C#.</summary>
    private const string Nothing = " default!";

    internal static readonly HashSet<string> Void =
        ["area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr"];

    /// <summary>What comes after a sign when the name of the tag is what is missing.</summary>
    private static readonly Regex s_attribute = new(@"\G\s+(\{|[\w:-]+=[^=>])");

    private readonly List<Piece> _pieces = [];
    private readonly List<JsxPart> _parts = [];
    private readonly List<JsxError> _errors = [];

    /// <summary>The elements around the current position.</summary>
    private readonly Stack<JsxPart> _open = new();
    private int _position;

    public IReadOnlyList<JsxError> Errors => _errors;

    /// <summary>The parts of the file that aren't C# outside markup. One that is in another comes after it.</summary>
    public IReadOnlyList<JsxPart> Parts => _parts;

    /// <summary>The C# in the file, with a call in place of each piece of markup.</summary>
    public MappedText Run() => Code(end: null);

    /// <summary>The class with a method for each piece of markup.</summary>
    public string MarkupClass()
    {
        var output = new StringBuilder();
        output.Append($"internal static class {className}\n{{\n");
        for (var i = 0; i < _pieces.Count; i++)
        {
            output.Append($"    public static global::Norrsken.Glimt.Template View{i}() => {_pieces[i].Server()};\n");
        }

        return output.Append("}\n").ToString();
    }

    /// <summary>The pieces of markup, by the method that stands for each.</summary>
    internal IEnumerable<KeyValuePair<string, Piece>> Pieces() =>
        _pieces.Select((piece, i) => new KeyValuePair<string, Piece>($"{className}.View{i}", piece));

    private MarkupWriter CreateWriter()
    {
        var index = _pieces.Count;
        _pieces.Add(null!);
        return new(Line, $"global::Norrsken.Glimt.Markup.Create(global::{className}.View{index}()", piece => _pieces[index] = piece);
    }

    /// <summary>Copies C# up to the bracket that closes the current one, and rewrites the markup on the way.</summary>
    private MappedText Code(char? end)
    {
        // Even where there is no code, something can be written.
        var output = new MappedText().Copy(source, _position, 0);
        var depth = 0;
        while (_position < source.Length)
        {
            var c = source[_position];
            if (c == end && depth == 0)
            {
                return output;
            }

            if (end is not null && c == '<' && (IsClosingTag || source[LastBefore(_position)] == '.'))
            {
                // Neither can be in C#, so the end is what is missing.
                break;
            }

            if (c is '"' or '\'' or '$' or '@')
            {
                Copy(output, StringLength());
            }
            else if (At("//"))
            {
                var line = source.IndexOf('\n', _position);
                Copy(output, (line < 0 ? source.Length : line) - _position);
            }
            else if (At("/*"))
            {
                Copy(output, Math.Min(Find("*/") + 2, source.Length) - _position);
            }
            else if (c == '<' && StartsMarkup)
            {
                output.Add(Markup()).Copy(source, _position, 0);
            }
            else
            {
                depth += c is '{' ? 1 : c is '}' ? -1 : 0;
                Copy(output, 1);
            }
        }

        if (end is not null)
        {
            Error($"'{end}' is missing.");
        }

        return output;
    }

    private bool IsClosingTag => At("</") && _position + 2 < source.Length && char.IsLetter(source[_position + 2]);

    /// <summary>
    /// A less-than sign and a type argument list always follow a name, a value or a closing bracket. Markup never does.
    /// </summary>
    private bool StartsMarkup
    {
        get
        {
            var next = _position + 1 < source.Length ? source[_position + 1] : '\n';
            // Where the code ends after the sign, a tag is about to be written. A pattern such as "< 5" goes on.
            if (!char.IsLetter(next) && next is not ('>' or ')' or '}' or ']' or ';' or ',' or '\r' or '\n') && !s_attribute.IsMatch(source, _position + 1))
            {
                return false;
            }

            var last = LastBefore(_position);
            if (last < 0 || !char.IsLetterOrDigit(source[last]) && source[last] is not ('_' or ')' or ']' or '"' or '\'' or '>')
                || Ends("=>"))
            {
                return true;
            }

            return Ends("return") && (last == 5 || !char.IsLetterOrDigit(source[last - 6]));

            bool Ends(string text) =>
                last + 1 >= text.Length && string.CompareOrdinal(source, last + 1 - text.Length, text, 0, text.Length) == 0;
        }
    }

    /// <summary>Where the last sign before a place is, or -1.</summary>
    private int LastBefore(int position)
    {
        do
        {
            position--;
        }
        while (position >= 0 && char.IsWhiteSpace(source[position]));

        return position;
    }

    /// <summary>One element, component or fragment, as a C# expression.</summary>
    private MappedText Markup()
    {
        if (IsComponent)
        {
            return ComponentCall();
        }

        var html = CreateWriter();
        var element = Element(html);
        return html.Finish(Line, element);
    }

    private bool IsComponent => _position + 1 < source.Length && char.IsUpper(source[_position + 1]);

    /// <summary>Reads the start of a tag, up to the attributes.</summary>
    private JsxPart Tag()
    {
        var start = _position++;
        var tag = new JsxPart(JsxPartKind.Tag, start, Name()) { End = _position };
        _parts.Add(tag);
        return tag;
    }

    /// <summary>Whether a tag ends here though its end isn't written, because nothing in a tag can start like this.</summary>
    private bool IsUnfinished(JsxPart tag)
    {
        if (_position < source.Length && source[_position] is not ('<' or ')' or '}' or ']' or ';' or ','))
        {
            return false;
        }

        Error($"<{tag.Name}> is missing '>'.", tag);
        return true;
    }

    private Node Element(MarkupWriter html)
    {
        var tag = Tag();
        var name = tag.Name;
        if (At(">") && name.Length == 0)
        {
            var fragment = new FragmentNode();
            tag.End = ++_position;
            Children(html, tag, fragment.Children);
            return fragment;
        }

        if (name.Length == 0)
        {
            Error("Expected the name of an element.");
            if (!s_attribute.IsMatch(source, _position))
            {
                return new FragmentNode();
            }
        }

        var element = new ElementNode(name);

        while (true)
        {
            SkipSpace();
            tag.End = _position;
            if (At("/>"))
            {
                tag.End = _position += 2;
                return element;
            }

            if (At(">"))
            {
                tag.End = ++_position;
                break;
            }

            if (IsUnfinished(tag))
            {
                return element;
            }

            if (At("{"))
            {
                element.Attributes.Add((ElementNode.Spread, Spread(html, name)));
                continue;
            }

            var at = _position;
            var attribute = Name();
            if (attribute.Length == 0)
            {
                Error($"Expected an attribute or '>' in <{name}>.");
                SkipUnknown();
                continue;
            }

            tag.Attributes.Add(attribute);
            if (ElementNode.Problem(attribute) is { } problem)
            {
                Error(problem, at, attribute.Length);
            }

            if (attribute.StartsWith("class:"))
            {
                SkipSpace();
                if (!At("={"))
                {
                    Error($"Expected a condition, as in {attribute}={{true}}.", at, attribute.Length);
                    continue;
                }

                _position++;
                var line = Line;
                element.Classes.Add((attribute.Substring("class:".Length), html.Hole(line, Value())));
                continue;
            }

            if (attribute == "class")
            {
                // It is written last, together with any class:name.
                if (!At("="))
                {
                    continue;
                }

                _position++;
                if (At("{"))
                {
                    var line = Line;
                    element.Class = html.Hole(line, Value());
                }
                else
                {
                    element.Class = Quoted();
                }

                continue;
            }

            if (!At("="))
            {
                element.Attributes.Add((attribute, null));
                continue;
            }

            _position++;
            if (At("{"))
            {
                var line = Line;
                var code = Value();
                element.Attributes.Add((attribute, attribute.StartsWith("on") ? html.Event(line, code) : html.Hole(line, code)));
            }
            else
            {
                element.Attributes.Add((attribute, Quoted()));
            }
        }

        if (Void.Contains(name))
        {
            return element;
        }

        Children(html, tag, element.Children);
        if (element.ContentProblem() is { } wrong)
        {
            Error(wrong, tag);
        }

        return element;
    }

    /// <summary>Several attributes in one value, as in {...tabs.List}. Returns the hole.</summary>
    private int Spread(MarkupWriter html, string name)
    {
        var at = _position;
        var line = Line;
        var code = Braces();
        var text = code.ToString();
        var dots = text.IndexOf("...", StringComparison.Ordinal);
        if (dots < 0 || text.Substring(0, dots).Trim().Length > 0)
        {
            Error($"Expected an attribute, as in name={{value}}, or {{...attributes}} in <{name}>.", at, _position - at);
            return html.Spread(line, code.Add(IsEmpty(text) ? Nothing : ""));
        }

        // Without the dots, on the same lines.
        code = new MappedText().Add(text.Substring(0, dots)).Add(code.Slice(TextSpan.FromBounds(dots + 3, text.Length)));
        return html.Spread(line, IsEmpty(code.ToString()) ? Missing(code, at) : code);
    }

    private void Children(MarkupWriter html, JsxPart tag, List<Node> nodes)
    {
        var content = new JsxPart(JsxPartKind.Content, _position, tag.Name);
        _parts.Add(content);
        _open.Push(tag);
        Nodes(html, tag, nodes);
        _open.Pop();
        content.End = tag.Closing?.Start ?? _position;
    }

    private void Nodes(MarkupWriter html, JsxPart tag, List<Node> nodes)
    {
        while (true)
        {
            var text = _position;
            while (_position < source.Length && source[_position] is not ('<' or '{'))
            {
                _position++;
            }

            var content = Collapse(source.Substring(text, _position - text));
            if (nodes.LastOrDefault() is TextNode last)
            {
                last.Text += content;
            }
            else if (content.Length > 0)
            {
                nodes.Add(new TextNode(content));
            }

            if (_position == source.Length)
            {
                Error($"<{tag.Name}> is never closed.", tag);
                return;
            }

            if (At("</"))
            {
                Closing(tag);
                return;
            }

            if (At("{"))
            {
                var line = Line;
                var code = Braces();
                // A hole can have only a comment in it.
                if (!IsEmpty(code.ToString()))
                {
                    nodes.Add(new HoleNode(html.Content(line, code)));
                }
                else if (keepsEmptyHoles)
                {
                    html.Hole(line, code.Add(Nothing));
                }
            }
            else if (IsComponent)
            {
                var line = Line;
                nodes.Add(new HoleNode(html.Hole(line, ComponentCall())));
            }
            else if (Element(html) is var node && node is FragmentNode fragment)
            {
                nodes.AddRange(fragment.Children);
            }
            else
            {
                nodes.Add(node);
            }
        }
    }

    /// <summary>Reads the closing tag of an element, unless it belongs to another element around it.</summary>
    private void Closing(JsxPart tag)
    {
        var start = _position;
        _position += 2;
        var name = Name();
        if (name != tag.Name && _open.Any(t => t.Name == name))
        {
            _position = start;
            Error($"<{tag.Name}> is never closed.", tag);
            return;
        }

        tag.Closing = new JsxPart(JsxPartKind.ClosingTag, start, name) { Opening = tag, End = _position };
        _parts.Add(tag.Closing);
        if (name != tag.Name)
        {
            Error($"Expected </{tag.Name}> but found </{name}>.", tag.Closing);
        }

        SkipSpace();
        if (At(">"))
        {
            tag.Closing.End = ++_position;
        }
        else if (name == tag.Name)
        {
            Error($"</{name}> is missing '>'.", tag.Closing);
        }
    }

    private MappedText ComponentCall()
    {
        var call = new LineWriter(Line);
        var tag = Tag();
        var name = tag.Name;
        call.Write(new MappedText().Add("global::Norrsken.Glimt.Markup.Component(() => ").Copy(source, tag.NameSpan.Start, name.Length).Add("("));
        var separator = "";
        while (true)
        {
            SkipSpace();
            tag.End = _position;
            if (At("/>"))
            {
                tag.End = _position += 2;
                break;
            }

            call.MoveTo(Line);
            if (At(">"))
            {
                tag.End = ++_position;
                var children = CreateWriter();
                var fragment = new FragmentNode();
                Children(children, tag, fragment.Children);
                call.Write(new MappedText().Add($"{separator}children: ").Add(children.Finish(Line, fragment)));
                break;
            }

            if (IsUnfinished(tag))
            {
                break;
            }

            var at = _position;
            var argument = Name();
            if (argument.Length == 0)
            {
                Error($"Expected an argument or '>' in <{name}>.");
                SkipUnknown();
                continue;
            }

            tag.Attributes.Add(argument);
            var value = new MappedText();
            if (!At("="))
            {
                value.Add("true");
            }
            else
            {
                _position++;
                value.Add(At("{") ? Value() : new MappedText().Add(SymbolDisplay.FormatLiteral(Quoted(), true)));
            }

            call.Write(new MappedText().Add(separator).Copy(source, at, argument.Length).Add(": ").Add(value));
            separator = ", ";
        }

        call.MoveTo(Line);
        call.Write("))");
        return call.Output;
    }

    /// <summary>The C# between two braces.</summary>
    private MappedText Braces()
    {
        var hole = new JsxPart(JsxPartKind.Hole, ++_position);
        _parts.Add(hole);
        var code = Code('}');
        hole.End = _position;
        if (At("}"))
        {
            _position++;
        }

        return code;
    }

    /// <summary>The C# between two braces, which has to be there.</summary>
    private MappedText Value()
    {
        var at = _position;
        var code = Braces();
        return IsEmpty(code.ToString()) ? Missing(code, at) : code;
    }

    private MappedText Missing(MappedText code, int start)
    {
        Error("Expected a value between the braces.", start, _position - start);
        return code.Add(Nothing);
    }

    private static bool IsEmpty(string code) => string.IsNullOrWhiteSpace(code) || SyntaxFactory.ParseExpression(code).IsMissing;

    /// <summary>What is between two quotes.</summary>
    private string Quoted()
    {
        var quote = _position < source.Length ? source[_position] : ' ';
        if (quote is not ('"' or '\''))
        {
            Error("Expected a quoted value or '{'.");
            return "";
        }

        var start = ++_position;
        var end = Find(quote.ToString());
        _parts.Add(new(JsxPartKind.Text, start) { End = end });
        _position = Math.Min(end + 1, source.Length);
        return source.Substring(start, end - start);
    }

    private string Name()
    {
        var start = _position;
        while (_position < source.Length && (char.IsLetterOrDigit(source[_position]) || source[_position] is '-' or '_' or '.' or ':'))
        {
            _position++;
        }

        return source.Substring(start, _position - start);
    }

    /// <summary>Length of the string or character that starts here, or 1 when it is just a sign.</summary>
    private int StringLength()
    {
        var expression = SyntaxFactory.ParseExpression(source, _position, consumeFullText: false);
        var literal = expression.DescendantNodesAndSelf()
            .FirstOrDefault(n => n.SpanStart == 0 && n is LiteralExpressionSyntax or InterpolatedStringExpressionSyntax);
        return literal is { SpanStart: 0 } ? literal.Span.Length : 1;
    }

    /// <summary>JSX's rule: lines are trimmed and joined, and space within a line is kept.</summary>
    private static string Collapse(string text)
    {
        var lines = text.Split('\n');
        if (lines.Length == 1)
        {
            return text;
        }

        var kept = lines.Select((line, i) =>
            i == 0 ? line.TrimEnd() : i == lines.Length - 1 ? line.TrimStart() : line.Trim());
        return string.Join(" ", kept.Where(l => l.Length > 0));
    }

    private int Line => source.Take(_position).Count(c => c == '\n');

    private bool At(string text) => string.CompareOrdinal(source, _position, text, 0, text.Length) == 0;

    /// <summary>Where a text comes next. When it doesn't, it is an error, and as if it came at the end.</summary>
    private int Find(string text)
    {
        var found = source.IndexOf(text, _position, StringComparison.Ordinal);
        if (found < 0)
        {
            Error($"{text} is missing.");
        }

        return found < 0 ? source.Length : found;
    }

    private void SkipSpace()
    {
        while (_position < source.Length && char.IsWhiteSpace(source[_position]))
        {
            _position++;
        }
    }

    /// <summary>Goes on to where something in a tag can start.</summary>
    private void SkipUnknown()
    {
        if (At("={"))
        {
            // Only the name is missing.
            _position++;
            Braces();
            return;
        }

        do
        {
            _position++;
        }
        while (_position < source.Length && !char.IsLetterOrDigit(source[_position]) && !char.IsWhiteSpace(source[_position])
            && source[_position] is not ('{' or '/' or '>' or '<' or ')' or '}' or ']' or ';' or ','));
    }

    private void Copy(MappedText output, int length)
    {
        output.Copy(source, _position, length);
        _position += length;
    }

    private void Error(string message) => Error(message, _position, 0);

    private void Error(string message, JsxPart part) => Error(message, part.Start, part.NameSpan.End - part.Start);

    private void Error(string message, int start, int length) => _errors.Add(new(message, new(start, length)));
}
