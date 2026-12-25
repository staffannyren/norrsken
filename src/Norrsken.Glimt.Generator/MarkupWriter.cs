using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Norrsken.Glimt.Generator;

internal enum HoleKind
{
    Content,
    Attribute,
    Event,
}

/// <summary>Writes code and keeps it on the same lines as in the source.</summary>
internal class LineWriter(int line)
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

/// <summary>Builds the call for one piece of markup, and its TSX.</summary>
internal sealed class MarkupWriter : LineWriter
{
    private const string Functions = "global::Norrsken.Glimt.Markup";
    private readonly StringBuilder _tsx = new();
    private readonly List<string> _parameters = [];
    private readonly Action<(string Tsx, string Parameters, string Server)> _finished;

    public MarkupWriter(int line, string call, Action<(string, string, string)> finished) : base(line)
    {
        _finished = finished;
        Write(call);
    }

    /// <summary>Adds to the TSX, and returns what was added.</summary>
    public string Text(string text)
    {
        // A dollar sign means an argument in [Emit].
        text = text.Replace("$", "&#36;");
        _tsx.Append(text);
        return text;
    }

    /// <summary>
    /// Adds an argument for the key of an element. SolidJS numbers an element before what is in it, so the key must be
    /// an argument before the holes. It isn't in the TSX, because SolidJS adds its own.
    /// </summary>
    public int Key() => Argument($"{Functions}.Key()", "string key");

    public HoleNode Hole(int line, string code, HoleKind kind)
    {
        var expression = SyntaxFactory.ParseExpression(code);
        var constant = expression is LiteralExpressionSyntax { Token.Value: string or char or int } literal
            ? literal.Token.ValueText
            : null;
        MoveTo(line);
        var index = Argument(
            kind switch
            {
                HoleKind.Event => $"{Functions}.On({code})",
                HoleKind.Attribute => $"{Functions}.Attribute({Functions}.Show({code}))",
                _ when constant is null && CanBeConstant(expression) => $"{Functions}.Value({Functions}.Show({code}))",
                _ => $"{Functions}.Show({code})",
            },
            "object? hole");
        _tsx.Append($"{{${index}}}");
        return new(index, constant);
    }

    /// <summary>Adds TSX that refers to arguments.</summary>
    public void Code(string tsx) => _tsx.Append(tsx);

    /// <summary>Adds an argument for the value of an attribute, without putting it in the TSX.</summary>
    public int AttributeArgument(int line, string code)
    {
        MoveTo(line);
        return Argument($"{Functions}.Attribute({Functions}.Show({code}))", "object? hole");
    }

    /// <summary>Adds an argument for whether something is so, without putting it in the TSX.</summary>
    public int Condition(int line, string code)
    {
        MoveTo(line);
        return Argument(code, "bool hole");
    }

    public string Finish(int line, Node node)
    {
        _finished((_tsx.ToString(), string.Join(", ", _parameters), node.View()));
        MoveTo(line);
        Write(")");
        return ToString();
    }

    private int Argument(string code, string parameter)
    {
        Write(_parameters.Count > 0 ? ", " : "");
        Write(code);
        _parameters.Add(parameter + _parameters.Count);
        return _parameters.Count - 1;
    }

    /// <summary>
    /// SolidJS's compiler works out what it can of an expression, such as a variable that is always "a", and then writes
    /// other HTML. The server can't know that, so such expressions are hidden from the compiler.
    /// </summary>
    private static bool CanBeConstant(ExpressionSyntax expression) =>
        !expression.DescendantNodesAndSelf().Any(n =>
            n is InvocationExpressionSyntax or ElementAccessExpressionSyntax
            || n is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: var name } } && char.IsLower(name[0]));
}
