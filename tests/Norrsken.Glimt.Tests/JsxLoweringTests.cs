using Norrsken.Glimt.Generator;

namespace Norrsken.Glimt.Tests;

public class JsxLoweringTests
{
    [Theory]
    [InlineData("return <p>Hej</p>;", "return Create(X.View0());")]
    [InlineData("x = <a href=\"/\" title={t}>{n + 1}</a>;", "x = Create(X.View0(), () => Show(t), () => Show(n + 1));")]
    [InlineData("x = <b onclick={Save}>{\"}\"}</b>;", "x = Create(X.View0(), () => On(Save), () => Show(\"}\"));")]
    [InlineData("x = <b {...a} id=\"c\">{d}</b>;", "x = Create(X.View0(), () => Spread(a), () => Show(d));")]
    [InlineData("return <p>{/* later */}</p>;", "return Create(X.View0());")]
    [InlineData("x = <p>{a ? 1 : 2}</p>;", "x = Create(X.View0(), () => Show(a ? 1 : 2));")]
    [InlineData("x = <p>{a ? <b/> : c}</p>;", "x = Create(X.View0(), () => When(() => a  , () => Show(Create(X.View1()) ) , () => Show(c)));")]
    public void Turns_markup_into_a_call_with_a_lambda_for_each_hole(string source, string code) =>
        Assert.Equal(code, Short(new JsxLowering(source, "X").Run()));

    [Theory]
    [InlineData("<br/>", @"$.template(""<br>"", [], true)", "output.Html('<br>');")]
    [InlineData("<><i>$1</i></>", @"$.template(""<i>$1</i>"", [])", "output.Html('<i>$1</i>');")]
    [InlineData("<b title={a}>x{b}</b>", @"$.template(""<b>x<!--$--><!--/--></b>"", [[[0],""attribute"",0,""title""], [[0,1],""hole"",1]], true)",
        "output.Html('<b'); output.Attribute('title', holes[0]()); output.Html('>x'); output.Hole(holes[1], true); output.Html('</b>');")]
    [InlineData("<p>{a}</p>", @"$.template(""<p></p>"", [[[0],""content"",0]], true)", "output.Html('<p>'); output.Hole(holes[0], false); output.Html('</p>');")]
    [InlineData("<b {...a} c>d</b>", @"$.template(""<b c>d</b>"", [[[0],""spread"",0]], true)",
        "output.Html('<b'); output.Spread(holes[0]()); output.Html(' c>d</b>');")]
    [InlineData("<path d=\"M\"/>", @"$.template(""<path d=\""M\""></path>"", [], true, true)", "output.Html('<path d=\\\"M\\\"></path>');")]
    public void Writes_a_template_for_the_browser_and_the_server(string markup, string browser, string server)
    {
        var lowering = new JsxLowering($"return {markup};", "X");
        lowering.Run();

        Assert.Contains(server.Replace('\'', '"'), lowering.MarkupClass());
        Assert.Equal(browser, Assert.Single(lowering.Pieces()).Value.Browser());
    }

    [Fact]
    public void A_component_tag_becomes_a_call_with_named_arguments() =>
        Assert.Equal(
            "return Component(() => Row(id: 1, text: \"a\", big: true, children: Create(X.View0())));",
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
    [InlineData("<p {x}/>", "Expected an attribute, as in name={value}, or {...attributes} in <p>.")]
    [InlineData("<table><tr/></table>", "Put <tr> in <tbody>.")]
    [InlineData("<textarea>a{x}</textarea>", "<textarea> can only have a text or a single value in it. Use {$\"...\"} to put them together.")]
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
