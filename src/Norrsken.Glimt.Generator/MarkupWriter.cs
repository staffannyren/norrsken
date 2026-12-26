using System;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Norrsken.Glimt.Generator;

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

/// <summary>Builds the call for one piece of markup: a lambda for each hole.</summary>
internal sealed class MarkupWriter : LineWriter
{
    private const string Functions = "global::Norrsken.Glimt.Markup";
    private readonly Action<Piece> _finished;
    private int _holes;

    public MarkupWriter(int line, string call, Action<Piece> finished) : base(line)
    {
        _finished = finished;
        Write(call);
    }

    /// <summary>Adds a hole, and returns its number.</summary>
    public int Hole(int line, string code) => Add(line, $"{Functions}.Show({code})");

    public int Event(int line, string code) => Add(line, $"{Functions}.On({code})");

    public int Spread(int line, string code) => Add(line, $"{Functions}.Spread({code})");

    /// <summary>Adds a hole for what is in an element.</summary>
    public int Content(int line, string code) => Add(line, Choice(SyntaxFactory.ParseExpression(code)));

    public string Finish(int line, Node node)
    {
        _finished(new(node));
        MoveTo(line);
        Write(")");
        return ToString();
    }

    private int Add(int line, string code)
    {
        MoveTo(line);
        Write(", () => " + code);
        return _holes++;
    }

    /// <summary>
    /// A choice between views gets its condition apart, so that a view isn't made again when the condition is still so.
    /// </summary>
    private static string Choice(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parentheses && parentheses.ToFullString() == parentheses.ToString())
        {
            expression = parentheses.Expression;
        }

        return expression is ConditionalExpressionSyntax choice && expression.ToString().Contains($"{Functions}.C")
            ? $"{Functions}.When(() => {choice.Condition.ToFullString()}{Trivia(choice.QuestionToken)}, () => {Choice(choice.WhenTrue)}"
                + $"{Trivia(choice.ColonToken)}, () => {Choice(choice.WhenFalse)})"
            : $"{Functions}.Show({expression.ToFullString()})";

        // Line breaks and comments.
        static string Trivia(SyntaxToken token) => token.LeadingTrivia.ToFullString() + token.TrailingTrivia.ToFullString();
    }
}
