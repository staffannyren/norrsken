using System;
using System.Linq;
using System.Text;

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
    private readonly Action<string, int> _finished;
    private int _holes;

    public MarkupWriter(int line, string call, Action<string, int> finished) : base(line)
    {
        _finished = finished;
        Write(call);
    }

    // A dollar sign means an argument in [Emit].
    public void Text(string text) => _tsx.Append(text.Replace("$", "&#36;"));

    public void Hole(int line, string code, HoleKind kind)
    {
        _tsx.Append($"{{${_holes}}}");
        Write(_holes++ > 0 ? ", " : "");
        MoveTo(line);
        Write(kind switch
        {
            HoleKind.Event => $"{Functions}.On({code})",
            HoleKind.Attribute => $"{Functions}.Attribute({Functions}.Show({code}))",
            _ => $"{Functions}.Show({code})",
        });
    }

    public string Finish(int line)
    {
        _finished(_tsx.ToString(), _holes);
        MoveTo(line);
        Write(")");
        return ToString();
    }
}
