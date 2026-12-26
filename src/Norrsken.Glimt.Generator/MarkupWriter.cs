using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Norrsken.Glimt.Generator;

/// <summary>Writes code and keeps it on the same lines as in the source.</summary>
internal class LineWriter(int line)
{
    private int _line = line;

    /// <summary>What is written so far.</summary>
    public MappedText Output { get; } = new();

    public void MoveTo(int line)
    {
        Output.Add(new string('\n', Math.Max(0, line - _line)));
        _line = Math.Max(_line, line);
    }

    public void Write(string code) => Write(new MappedText().Add(code));

    public void Write(MappedText code)
    {
        Output.Add(code);
        _line += code.ToString().Count(c => c == '\n');
    }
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
    public int Hole(int line, MappedText code) => Add(line, Call("Show", code));

    public int Event(int line, MappedText code) => Add(line, Call("On", code));

    public int Spread(int line, MappedText code) => Add(line, Call("Spread", code));

    /// <summary>Adds a hole for what is in an element.</summary>
    public int Content(int line, MappedText code) => Add(line, Choice(code, SyntaxFactory.ParseExpression(code.ToString())));

    public MappedText Finish(int line, Node node)
    {
        _finished(new(node));
        MoveTo(line);
        Write(")");
        return Output;
    }

    private int Add(int line, MappedText code)
    {
        MoveTo(line);
        Write(new MappedText().Add(", () => ").Add(code));
        return _holes++;
    }

    private static MappedText Call(string function, MappedText code) => new MappedText().Add($"{Functions}.{function}(").Add(code).Add(")");

    /// <summary>
    /// A choice between views gets its condition apart, so that a view isn't made again when the condition is still so.
    /// </summary>
    private static MappedText Choice(MappedText code, ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parentheses && parentheses.FullSpan == parentheses.Span)
        {
            expression = parentheses.Expression;
        }

        return expression is ConditionalExpressionSyntax choice && expression.ToString().Contains($"{Functions}.C")
            ? new MappedText().Add($"{Functions}.When(() => ").Add(code.Slice(choice.Condition.FullSpan)).Add(Trivia(choice.QuestionToken))
                .Add(", () => ").Add(Choice(code, choice.WhenTrue)).Add(Trivia(choice.ColonToken))
                .Add(", () => ").Add(Choice(code, choice.WhenFalse)).Add(")")
            : Call("Show", code.Slice(expression.FullSpan));

        // Line breaks and comments.
        static string Trivia(SyntaxToken token) => token.LeadingTrivia.ToFullString() + token.TrailingTrivia.ToFullString();
    }
}
