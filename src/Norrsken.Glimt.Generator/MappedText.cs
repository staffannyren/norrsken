using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.CodeAnalysis.Text;

namespace Norrsken.Glimt.Generator;

/// <summary>Generated code, and where in the source file the parts that are copied from it come from.</summary>
internal sealed class MappedText
{
    private readonly StringBuilder _text = new();
    private readonly List<(int Start, int Source, int Length)> _copies = [];

    /// <summary>What is copied: where it starts here, where it starts in the source, and how long it is. It can be empty.</summary>
    public IReadOnlyList<(int Start, int Source, int Length)> Copies => _copies;

    public MappedText Add(string generated)
    {
        _text.Append(generated);
        return this;
    }

    public MappedText Add(MappedText other)
    {
        foreach (var (start, source, length) in other._copies)
        {
            AddCopy(_text.Length + start, source, length);
        }

        return Add(other._text.ToString());
    }

    /// <summary>Copies a part of the source.</summary>
    public MappedText Copy(string source, int start, int length)
    {
        AddCopy(_text.Length, start, length);
        _text.Append(source, start, length);
        return this;
    }

    public MappedText Slice(TextSpan span)
    {
        var slice = new MappedText().Add(_text.ToString(span.Start, span.Length));
        foreach (var (start, source, length) in _copies)
        {
            var from = Math.Max(start, span.Start);
            var to = Math.Min(start + length, span.End);
            if (from <= to)
            {
                slice.AddCopy(from - span.Start, source + from - start, to - from);
            }
        }

        return slice;
    }

    public override string ToString() => _text.ToString();

    private void AddCopy(int start, int source, int length)
    {
        if (_copies.Count > 0 && _copies[_copies.Count - 1] is var last && last.Start + last.Length == start && last.Source + last.Length == source)
        {
            _copies[_copies.Count - 1] = (last.Start, last.Source, last.Length + length);
        }
        else
        {
            _copies.Add((start, source, length));
        }
    }
}
