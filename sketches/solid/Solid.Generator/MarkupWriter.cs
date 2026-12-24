using System;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;

namespace Solid.Generator;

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

/// <summary>Builds the C# for one piece of markup.</summary>
internal abstract class MarkupWriter(int line) : LineWriter(line)
{
    public virtual string VoidEnd => ">";
    public virtual string FragmentStart => "";
    public virtual string FragmentEnd => "";

    public abstract void Text(string text);

    /// <param name="line">The line that the code starts on.</param>
    /// <param name="code">The C# in the hole.</param>
    /// <param name="kind">Where the hole is.</param>
    /// <param name="isFixed">True for a literal, a function or a component, which are never computed again as a whole.</param>
    public abstract void Hole(int line, string code, HoleKind kind, bool isFixed);

    public abstract string Finish(int line);
}

/// <summary>Builds <c>Html($"...")</c>. A hole is the only place in the string where a line can break.</summary>
internal sealed class HtmlWriter : MarkupWriter
{
    public HtmlWriter(int line) : base(line) => Write("Html($\"");

    public override void Text(string text) =>
        Write(SymbolDisplay.FormatLiteral(text, false).Replace("\"", "\\\"").Replace("{", "{{").Replace("}", "}}"));

    /// <summary>Like in Solid, an expression becomes a function, so that only the hole runs again.</summary>
    public override void Hole(int line, string code, HoleKind kind, bool isFixed)
    {
        Write("{");
        MoveTo(line);
        Write(isFixed || kind == HoleKind.Event ? $"({code})}}" : $"(() => ({code}))}}");
    }

    public override string Finish(int line)
    {
        Write("\"");
        MoveTo(line);
        Write(")");
        return ToString();
    }
}
