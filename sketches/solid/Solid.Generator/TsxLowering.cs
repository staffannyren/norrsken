using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;

namespace Solid.Generator;

/// <summary>
/// Prepares markup for Metano, which translates C# to TypeScript. Each piece becomes a call to a method of its own,
/// whose [Emit] attribute holds the markup as TSX. Metano puts the translated expressions back in the holes.
/// </summary>
public sealed class TsxLowering(string source, string className) : JsxLowering(source)
{
    private readonly List<(string Tsx, int Holes)> _pieces = [];

    public override string Run()
    {
        var output = new StringBuilder(base.Run());
        output.Append($"\n#line default\n[Metano.Annotations.Ignore] internal static class {className}\n{{\n");
        for (var i = 0; i < _pieces.Count; i++)
        {
            var parameters = string.Join(", ", Enumerable.Range(0, _pieces[i].Holes).Select(n => $"object? hole{n}"));
            output.Append($"    [Metano.Annotations.Emit({SymbolDisplay.FormatLiteral(_pieces[i].Tsx, true)})] ")
                .Append($"public static Solid.View View{i}({parameters}) => throw null!;\n");
        }

        return output.Append("}\n").ToString();
    }

    private protected override MarkupWriter CreateWriter(int line)
    {
        _pieces.Add(default);
        return new TsxWriter(line, this, _pieces.Count - 1);
    }

    private sealed class TsxWriter : MarkupWriter
    {
        private readonly StringBuilder _tsx = new();
        private readonly TsxLowering _owner;
        private readonly int _index;
        private int _holes;

        public TsxWriter(int line, TsxLowering owner, int index) : base(line)
        {
            (_owner, _index) = (owner, index);
            Write($"{owner.ClassName}.View{index}(");
        }

        public override string VoidEnd => " />";
        public override string FragmentStart => "<>";
        public override string FragmentEnd => "</>";

        // A dollar sign means an argument in [Emit].
        public override void Text(string text) => _tsx.Append(text.Replace("$", "&#36;"));

        public override void Hole(int line, string code, HoleKind kind, bool isFixed)
        {
            _tsx.Append($"{{${_holes}}}");
            Write(_holes++ > 0 ? ", " : "");
            MoveTo(line);
            Write(kind switch
            {
                HoleKind.Event => $"On({code})",
                HoleKind.Attribute => $"Attribute(Show({code}))",
                _ => $"Show({code})",
            });
        }

        public override string Finish(int line)
        {
            _owner._pieces[_index] = (_tsx.ToString(), _holes);
            MoveTo(line);
            Write(")");
            return ToString();
        }
    }

    private string ClassName => className;
}
