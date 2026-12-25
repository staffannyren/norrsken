using Norrsken.Glimt.Generator;

namespace Norrsken.Glimt.Tests;

public class JsxLoweringTests
{
    [Theory]
    [InlineData("return <p>Hej</p>;", "return X.View0(Key());", "<p>Hej</p>")]
    [InlineData("return <br/>;", "return X.View0(Key());", "<br />")]
    [InlineData("x = <a href=\"/\" title={t}>{n + 1}</a>;", "x = X.View0(Key(), Attribute(Show(t)), Value(Show(n + 1)));", "<a href=\"/\" title={$1}>{$2}</a>")]
    [InlineData("x = <b onclick={Save}>{\"}\"}</b>;", "x = X.View0(Key(), On(Save), Show(\"}\"));", "<b onclick={$1}>{$2}</b>")]
    [InlineData("return <><i>$1</i></>;", "return X.View0(Key());", "<><i>&#36;1</i></>")]
    [InlineData("return <p>{/* later */}</p>;", "return X.View0(Key());", "<p></p>")]
    public void Splits_markup_into_a_call_and_TSX(string source, string code, string tsx)
    {
        var lowering = new JsxLowering(source, "X");

        Assert.Equal(code, Short(lowering.Run()));
        Assert.Contains($"Emit({Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(tsx, true)})", lowering.MarkupClass());
    }

    [Fact]
    public void A_component_tag_becomes_a_call_with_named_arguments() =>
        Assert.Equal(
            "return Component(() => Row(id: 1, text: \"a\", big: true, children: X.View0(Key())));",
            Short(new JsxLowering("return <Row id={1} text=\"a\" big><i>b</i></Row>;", "X").Run()));

    [Theory]
    [InlineData("var x = a < b && c > d;")]
    [InlineData("List<string> x = Make<int, string>(1);")]
    [InlineData("var x = \"<p>\" + $\"<b>{a}</b>\" + '<'; // <p>")]
    [InlineData("static T Get<T>() where T : new() => new();")]
    public void Leaves_other_code_alone(string source) => Assert.Equal(source, new JsxLowering(source, "X").Run());

    [Fact]
    public void Keeps_code_on_its_line()
    {
        const string source = "x = <div\n  class={a}\n>\n  text\n  {b}\n  <Row\n    id={c}\n  />\n</div>;\ny = d;";

        var lines = new JsxLowering(source, "X").Run().Split('\n');

        Assert.Equal(source.Split('\n').Length, lines.Length);
        Assert.Contains("(a)", lines[1]);
        Assert.Contains("(b)", lines[4]);
        Assert.Contains("id: c", lines[6]);
        Assert.Equal("y = d;", lines[9]);
    }

    [Theory]
    [InlineData("<p classList={x}/>", "Use class or class:name={condition} instead of classList.")]
    [InlineData("<p textContent={x}/>", "Write the content between the tags instead of in textContent.")]
    [InlineData("<p class:big/>", "Expected a condition, as in class:big={true}.")]
    [InlineData("<p innerHTML={x}>y</p>", "<p> can't have both innerHTML and content.")]
    public void Says_what_to_write_instead(string markup, string message)
    {
        var error = Assert.Throws<JsxException>(() => new JsxLowering($"return {markup};", "X").Run());

        Assert.Equal(message, error.Message);
        Assert.InRange(error.Position, 7, 20);
    }

    [Fact]
    public void Says_which_tag_is_wrong()
    {
        var error = Assert.Throws<JsxException>(() => new JsxLowering("return <p><b></p>;", "X").Run());

        Assert.Equal("Expected </b> but found </p>.", error.Message);
    }

    private static string Short(string code) => code.Replace("global::Norrsken.Glimt.Markup.", "").Replace("global::", "");
}
