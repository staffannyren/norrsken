using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Solid.Generator;

public sealed class JsxException(string message, int position) : Exception(message)
{
    public int Position { get; } = position;
}

/// <summary>
/// Rewrites markup to <c>Html($"...")</c> and component tags to method calls. Line numbers stay the same, so that
/// the C# compiler's errors point at the right line in the original file.
/// </summary>
public sealed class JsxLowering(string source)
{
    private static readonly HashSet<string> Void =
        ["area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr"];

    private int _position;

    public string Run() => Code(end: null);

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

        var html = new Interpolation(Line);
        Element(html);
        return html.Finish(Line);
    }

    private void Element(Interpolation html)
    {
        var start = _position;
        _position++;
        var name = Name();
        if (name.Length > 0)
        {
            html.Text("<" + name);
        }

        while (true)
        {
            SkipSpace();
            if (At("/>"))
            {
                _position += 2;
                html.Text(Void.Contains(name) ? ">" : $"></{name}>");
                return;
            }

            if (At(">"))
            {
                _position++;
                break;
            }

            var attribute = Name();
            if (attribute.Length == 0)
            {
                throw Error($"Expected an attribute or '>' in <{name}>.");
            }

            html.Text(" " + attribute);
            if (!At("="))
            {
                continue;
            }

            _position++;
            html.Text("=");
            if (At("{"))
            {
                Hole(html, isEvent: attribute.StartsWith("on"));
            }
            else
            {
                html.Text(Quoted());
            }
        }

        if (name.Length > 0)
        {
            html.Text(">");
            if (Void.Contains(name))
            {
                return;
            }
        }

        Children(html, name, start);
        if (name.Length > 0)
        {
            html.Text($"</{name}>");
        }
    }

    private void Children(Interpolation html, string name, int start)
    {
        while (true)
        {
            var text = _position;
            while (_position < source.Length && source[_position] is not ('<' or '{'))
            {
                _position++;
            }

            html.Text(Collapse(source.Substring(text, _position - text)));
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
                Hole(html, isEvent: false);
            }
            else if (char.IsUpper(source[_position + 1]))
            {
                var line = Line;
                html.Hole(line, ComponentCall());
            }
            else
            {
                Element(html);
            }
        }
    }

    /// <summary>Like in Solid, an expression in a hole becomes a function, so that only the hole runs again.</summary>
    private void Hole(Interpolation html, bool isEvent)
    {
        var line = Line;
        var code = Braces();
        var expression = SyntaxFactory.ParseExpression(code);
        if (expression.IsMissing)
        {
            return;
        }

        var isValue = isEvent || expression is LambdaExpressionSyntax or LiteralExpressionSyntax;
        html.Hole(line, isValue ? code : $"() => ({code})");
    }

    private string ComponentCall()
    {
        var start = _position;
        _position++;
        var name = Name();
        var call = new LineWriter(Line);
        call.Write($"Component(() => {name}(");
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
                var children = new Interpolation(Line);
                Children(children, name, start);
                call.Write($"{separator}children: {children.Finish(Line)}");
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

    /// <summary>Writes code and keeps it on the same lines as in the source.</summary>
    private class LineWriter(int line)
    {
        private readonly StringBuilder _output = new();
        private int _line = line;

        public void MoveTo(int line)
        {
            _output.Append('\n', Math.Max(0, line - _line));
            _line = Math.Max(_line, line);
        }

        public void Write(string code)
        {
            _output.Append(code);
            _line += code.Count(c => c == '\n');
        }

        public override string ToString() => _output.ToString();
    }

    /// <summary>Builds <c>Html($"...")</c>. A hole is the only place in the string where a line can break.</summary>
    private sealed class Interpolation : LineWriter
    {
        public Interpolation(int line) : base(line) => Write("Html($\"");

        public void Text(string text) =>
            Write(SymbolDisplay.FormatLiteral(text, false).Replace("\"", "\\\"").Replace("{", "{{").Replace("}", "}}"));

        public void Hole(int line, string code)
        {
            Write("{");
            MoveTo(line);
            Write($"({code})}}");
        }

        public string Finish(int line)
        {
            Write("\"");
            MoveTo(line);
            Write(")");
            return ToString();
        }
    }
}
