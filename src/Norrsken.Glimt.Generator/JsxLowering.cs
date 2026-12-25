using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Norrsken.Glimt.Generator;

public sealed class JsxException(string message, int position) : Exception(message)
{
    public int Position { get; } = position;
}

/// <summary>
/// Prepares C# with markup for Metano, which translates C# to TypeScript. Each piece of markup becomes a call to a
/// method of its own, whose [Emit] attribute holds the markup as TSX. Metano puts the translated expressions back in
/// the holes. Lines stay the same, so that the C# compiler's errors point at the right line in the original file.
/// </summary>
/// <param name="source">The contents of a .csjsx file.</param>
/// <param name="className">A name for the class with the methods, unique in the project.</param>
public sealed class JsxLowering(string source, string className)
{
    internal static readonly HashSet<string> Void =
        ["area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr"];

    private readonly List<(string Tsx, string Parameters, string Server)> _pieces = [];
    private int _position;

    /// <summary>The C# in the file, with a call in place of each piece of markup.</summary>
    public string Run() => Code(end: null);

    /// <summary>The class with a method for each piece of markup.</summary>
    public string MarkupClass()
    {
        var output = new StringBuilder();
        output.Append($"[Metano.Annotations.Ignore]\ninternal static class {className}\n{{\n");
        for (var i = 0; i < _pieces.Count; i++)
        {
            output.Append($"    [Metano.Annotations.Emit({SymbolDisplay.FormatLiteral(_pieces[i].Tsx, true)})]\n")
                .Append($"    public static global::Norrsken.Glimt.View View{i}({_pieces[i].Parameters}) =>\n        {_pieces[i].Server};\n");
        }

        return output.Append("}\n").ToString();
    }

    private MarkupWriter CreateWriter()
    {
        var index = _pieces.Count;
        _pieces.Add(default);
        return new(Line, $"global::{className}.View{index}(", piece => _pieces[index] = piece);
    }

    /// <summary>Copies C# up to the bracket that closes the current one, and rewrites the markup on the way.</summary>
    private string Code(char? end)
    {
        var output = new StringBuilder();
        var depth = 0;
        while (_position < source.Length)
        {
            var c = source[_position];
            if (c == end && depth == 0)
            {
                return output.ToString();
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
                Copy(output, Find("*/") + 2 - _position);
            }
            else if (c == '<' && StartsMarkup(output))
            {
                output.Append(Markup());
            }
            else
            {
                depth += c is '{' ? 1 : c is '}' ? -1 : 0;
                Copy(output, 1);
            }
        }

        return end is null ? output.ToString() : throw Error($"'{end}' is missing.");
    }

    /// <summary>
    /// A less-than sign and a type argument list always follow a name, a value or a closing bracket. Markup never does.
    /// </summary>
    private bool StartsMarkup(StringBuilder before)
    {
        var next = _position + 1 < source.Length ? source[_position + 1] : ' ';
        if (!char.IsLetter(next) && next != '>')
        {
            return false;
        }

        var text = before.ToString().TrimEnd();
        if (text.Length == 0)
        {
            return true;
        }

        var last = text[text.Length - 1];
        if (!char.IsLetterOrDigit(last) && last is not ('_' or ')' or ']' or '"' or '\'' or '>') || text.EndsWith("=>"))
        {
            return true;
        }

        return text.EndsWith("return") && (text.Length == 6 || !char.IsLetterOrDigit(text[text.Length - 7]));
    }

    /// <summary>One element, component or fragment, as a C# expression.</summary>
    private string Markup()
    {
        if (char.IsUpper(source[_position + 1]))
        {
            return ComponentCall();
        }

        var html = CreateWriter();
        var element = Element(html, outermost: true);
        return html.Finish(Line, element);
    }

    private Node Element(MarkupWriter html, bool outermost)
    {
        var start = _position;
        _position++;
        var name = Name();
        if (name.Length == 0)
        {
            SkipSpace();
            Expect('>');
            html.Text("<>");
            var fragment = new FragmentNode();
            Children(html, name, start, fragment.Children, outermost: true);
            html.Text("</>");
            return fragment;
        }

        html.Text("<" + name);
        var element = new ElementNode(name, outermost ? html.Key() : null);

        while (true)
        {
            SkipSpace();
            if (At("/>"))
            {
                _position += 2;
                html.Code(element.ClassTsx());
                html.Text(Void.Contains(name) ? " />" : $"></{name}>");
                return element;
            }

            if (At(">"))
            {
                _position++;
                break;
            }

            var at = _position;
            var attribute = Name();
            if (attribute.Length == 0)
            {
                throw Error($"Expected an attribute or '>' in <{name}>.");
            }

            if (ElementNode.Problem(attribute) is { } problem)
            {
                _position = at;
                throw Error(problem);
            }

            if (attribute.StartsWith("class:"))
            {
                SkipSpace();
                if (!At("={"))
                {
                    throw Error($"Expected a condition, as in {attribute}={{true}}.");
                }

                _position++;
                var line = Line;
                element.Classes.Add((attribute.Substring("class:".Length), html.Condition(line, Braces())));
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
                    element.Class = html.AttributeArgument(line, Braces());
                }
                else
                {
                    var quoted = Quoted();
                    element.Class = quoted.Substring(1, quoted.Length - 2);
                }

                continue;
            }

            html.Text(" " + attribute);
            if (!At("="))
            {
                element.Attributes.Add((attribute, null));
                continue;
            }

            _position++;
            html.Text("=");
            if (At("{"))
            {
                if (Hole(html, attribute.StartsWith("on") ? HoleKind.Event : HoleKind.Attribute) is { } hole)
                {
                    element.Attributes.Add((attribute, hole.Index));
                }
            }
            else
            {
                var value = Quoted();
                html.Text(value);
                element.Attributes.Add((attribute, value.Substring(1, value.Length - 2)));
            }
        }

        html.Code(element.ClassTsx());
        if (Void.Contains(name))
        {
            html.Text(" />");
            return element;
        }

        html.Text(">");
        Children(html, name, start, element.Children, outermost: false);
        if (element.Children.Count > 0 && element.Attributes.Any(a => a.Name == "innerHTML"))
        {
            _position = start;
            throw Error($"<{name}> can't have both innerHTML and content.");
        }

        html.Text($"</{name}>");
        return element;
    }

    private void Children(MarkupWriter html, string name, int start, List<Node> nodes, bool outermost)
    {
        while (true)
        {
            var text = _position;
            while (_position < source.Length && source[_position] is not ('<' or '{'))
            {
                _position++;
            }

            var content = html.Text(Collapse(source.Substring(text, _position - text)));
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
                _position = start;
                throw Error($"<{name}> is never closed.");
            }

            if (At("</"))
            {
                _position += 2;
                var closing = Name();
                if (closing != name)
                {
                    throw Error($"Expected </{name}> but found </{closing}>.");
                }

                SkipSpace();
                Expect('>');
                return;
            }

            if (At("{"))
            {
                if (Hole(html, HoleKind.Content) is { } hole)
                {
                    nodes.Add(hole);
                }
            }
            else if (char.IsUpper(source[_position + 1]))
            {
                var line = Line;
                nodes.Add(html.Hole(line, ComponentCall(), HoleKind.Content));
            }
            else
            {
                // Outside of an element, each element is an outermost one.
                nodes.Add(Element(html, outermost));
            }
        }
    }

    private HoleNode? Hole(MarkupWriter html, HoleKind kind)
    {
        var line = Line;
        var code = Braces();
        // A hole with only a comment in it.
        return SyntaxFactory.ParseExpression(code).IsMissing ? null : html.Hole(line, code, kind);
    }

    private string ComponentCall()
    {
        var start = _position;
        _position++;
        var name = Name();
        var call = new LineWriter(Line);
        call.Write($"global::Norrsken.Glimt.Markup.Component(() => {name}(");
        var separator = "";
        while (true)
        {
            SkipSpace();
            if (At("/>"))
            {
                _position += 2;
                break;
            }

            call.MoveTo(Line);
            if (At(">"))
            {
                _position++;
                var children = CreateWriter();
                children.Text("<>");
                var fragment = new FragmentNode();
                Children(children, name, start, fragment.Children, outermost: true);
                children.Text("</>");
                call.Write($"{separator}children: {children.Finish(Line, fragment)}");
                break;
            }

            var argument = Name();
            if (argument.Length == 0)
            {
                throw Error($"Expected an argument or '>' in <{name}>.");
            }

            var value = "true";
            if (At("="))
            {
                _position++;
                value = At("{") ? Braces() : SymbolDisplay.FormatLiteral(Quoted().Trim('"', '\''), true);
            }

            call.Write($"{separator}{argument}: {value}");
            separator = ", ";
        }

        call.MoveTo(Line);
        call.Write("))");
        return call.ToString();
    }

    private string Braces()
    {
        Expect('{');
        var code = Code('}');
        Expect('}');
        return code;
    }

    private string Quoted()
    {
        var quote = _position < source.Length ? source[_position] : ' ';
        if (quote is not ('"' or '\''))
        {
            throw Error("Expected a quoted value or '{'.");
        }

        var start = _position++;
        _position = Find(quote.ToString()) + 1;
        return source.Substring(start, _position - start);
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

    private int Find(string text)
    {
        var found = source.IndexOf(text, _position, StringComparison.Ordinal);
        return found >= 0 ? found : throw Error($"'{text}' is missing.");
    }

    private void Expect(char c)
    {
        if (!At(c.ToString()))
        {
            throw Error($"Expected '{c}'.");
        }

        _position++;
    }

    private void SkipSpace()
    {
        while (_position < source.Length && char.IsWhiteSpace(source[_position]))
        {
            _position++;
        }
    }

    private void Copy(StringBuilder output, int length)
    {
        output.Append(source, _position, length);
        _position += length;
    }

    private JsxException Error(string message) => new(message, Math.Min(_position, source.Length));
}
