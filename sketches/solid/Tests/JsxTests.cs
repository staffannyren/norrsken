using Solid.Generator;

namespace Tests;

public class JsxTests
{
    [Theory]
    [InlineData("return <p>Hej</p>;", """return Html($"<p>Hej</p>");""")]
    [InlineData("return <br/>;", """return Html($"<br>");""")]
    [InlineData("""x = <a href="/" title={t}>{n + 1}</a>;""", """x = Html($"<a href=\"/\" title={(() => (t))}>{(() => (n + 1))}</a>");""")]
    [InlineData("""x = <b onclick={Save}>{"}"}</b>;""", """x = Html($"<b onclick={(Save)}>{("}")}</b>");""")]
    [InlineData("return <Row id={1} text=\"a\" big />;", "return Component(() => Row(id: 1, text: \"a\", big: true));")]
    [InlineData("return <Box><i>a</i></Box>;", """return Component(() => Box(children: Html($"<i>a</i>")));""")]
    [InlineData("return ok ? <i/> : <></>;", """return ok ? Html($"<i></i>") : Html($"");""")]
    public void Lowers_markup(string source, string expected) => Assert.Equal(expected, new JsxLowering(source).Run());

    [Theory]
    [InlineData("var x = a < b && c > d;")]
    [InlineData("List<string> x = Make<int, string>(1);")]
    [InlineData("var x = \"<p>\" + $\"<b>{a}</b>\" + '<'; // <p>")]
    [InlineData("static T Get<T>() where T : new() => new();")]
    public void Leaves_other_code_alone(string source) => Assert.Equal(source, new JsxLowering(source).Run());

    [Fact]
    public void Lowers_markup_to_TSX_for_Metano()
    {
        var code = new TsxLowering("return <><input value={a} /><b onclick={Save}>$1 {n + 1}</b></>;", "X").Run();

        Assert.StartsWith("return X.View0(Attribute(Show(a)), On(Save), Show(n + 1));", code);
        Assert.Contains("""Emit("<><input value={$0} /><b onclick={$1}>&#36;1 {$2}</b></>")""", code);
        Assert.Contains("View View0(object? hole0, object? hole1, object? hole2)", code);
    }

    [Fact]
    public void Keeps_code_on_its_line()
    {
        const string source = "x = <div\n  class={a}\n>\n  text\n  {b}\n  <Row\n    id={c}\n  />\n</div>;\ny = d;";

        var lines = new JsxLowering(source).Run().Split('\n');

        Assert.Equal(source.Split('\n').Length, lines.Length);
        Assert.Contains("(a)", lines[1]);
        Assert.Contains("(b)", lines[4]);
        Assert.Contains("id: c", lines[6]);
        Assert.Equal("y = d;", lines[9]);
    }

    [Fact]
    public void Says_which_tag_is_wrong()
    {
        var error = Assert.Throws<JsxException>(() => new JsxLowering("return <p><b></p>;").Run());

        Assert.Equal("Expected </b> but found </p>.", error.Message);
    }
}
