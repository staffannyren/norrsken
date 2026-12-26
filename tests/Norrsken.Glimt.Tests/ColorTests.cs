using System.Runtime.CompilerServices;
using Norrsken.Glimt.Generator;
using TextMateSharp.Grammars;
using TextMateSharp.Internal.Grammars.Reader;
using TextMateSharp.Internal.Types;
using TextMateSharp.Registry;
using TextMateSharp.Themes;

namespace Norrsken.Glimt.Tests;

/// <summary>Checks that an editor sees the same markup as the translator does.</summary>
public class ColorTests
{
    private static readonly string s_repository = Path.GetFullPath(Path.Combine(ThisFile(), "..", "..", ".."));
    private static readonly IGrammar s_grammar = new Registry(new Grammars()).LoadGrammar("source.cs.jsx");

    [Theory]
    [InlineData("return <b>x</b>;", "<b></b>")]
    [InlineData("var x = a ? <A b=\"<i>\" c /> : <></>;", "<A/><></>")]
    [InlineData("View[] x = [<b/>, <br>, <A.B><i>{c}</i></A.B>];", "<b/><br><A.B><i></i></A.B>")]
    [InlineData("var x = For(items, i => <li a={() => { if (a < b) { c(); } }}>{i > 0 ? <b/> : null}</li>);", "<li><b/></li>")]
    [InlineData("return <p>it's a > b // {/* <i> } */} &amp;</p>;", "<p></p>")]
    [InlineData("if (a < b && c > d || a <b) { x = a<b; }", "")]
    [InlineData("Dictionary<string, List<int>> x = new Dictionary<string, List<int>>();", "")]
    [InlineData("var x = \"<b>\" + '<' + $\"{a}<i>\"; // <u>", "")]
    public void Only_markup_is_colored_as_markup(string code, string tags)
    {
        var line = $"class A {{ void B() {{ {code}";
        var colored = Tokens([line]).Where(t => t.Scopes.Any(s => s.StartsWith("punctuation.definition.tag") || s.StartsWith("entity.name.tag")));

        Assert.Equal(tags, string.Concat(colored.Select(t => t.Text)));
        // The translator agrees, and makes a call of each piece.
        Assert.Equal(tags.Length > 0, new JsxLowering(line + "}}", "X").Run().ToString() != line + "}}");
    }

    [Fact]
    public void The_code_after_markup_is_colored_as_code()
    {
        var pages = Directory.GetFiles(s_repository, "*.csjsx", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}")).ToList();

        Assert.NotEmpty(pages);
        // The last brace ends the class, and isn't in anything else.
        Assert.All(pages, page => Assert.Equal(
            ["source.cs.jsx", "punctuation.curlybrace.close.cs"],
            Tokens(File.ReadAllLines(page)).Last(t => t.Text.Trim().Length > 0).Scopes));
    }

    private static List<(string Text, List<string> Scopes)> Tokens(IEnumerable<string> lines)
    {
        var tokens = new List<(string, List<string>)>();
        IStateStack? state = null;
        foreach (var line in lines)
        {
            var result = s_grammar.TokenizeLine(line, state, TimeSpan.MaxValue);
            state = result.RuleStack;
            tokens.AddRange(result.Tokens.Select(t =>
                (line[Math.Min(t.StartIndex, line.Length)..Math.Min(t.EndIndex, line.Length)], t.Scopes)));
        }

        return tokens;
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;

    /// <summary>The grammar for markup, and the one for C# that editors have.</summary>
    private sealed class Grammars : IRegistryOptions
    {
        private readonly RegistryOptions _others = new(ThemeName.DarkPlus);

        public IRawGrammar GetGrammar(string scopeName)
        {
            if (scopeName != "source.cs.jsx")
            {
                return _others.GetGrammar(scopeName);
            }

            using var file = File.OpenText(Path.Combine(s_repository, "src", "csjsx", "csjsx.tmLanguage.json"));
            return GrammarReader.ReadGrammarSync(file);
        }

        public ICollection<string> GetInjections(string scopeName) => _others.GetInjections(scopeName);

        public IRawTheme GetTheme(string scopeName) => _others.GetTheme(scopeName);

        public IRawTheme GetDefaultTheme() => _others.GetDefaultTheme();
    }
}
