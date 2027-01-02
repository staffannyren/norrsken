using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Pageside.CSharp.Generator;

namespace Pageside.CSharp.Tests;

public class CsjsxGeneratorTests
{
    private const string Page = """
        namespace App;
        public static class Index { [Pageside.CSharp.Client] public static Pageside.CSharp.View Page(Model model) => <p>{model.Name}</p>; }
        """;

    /// <summary>The same page, when only the server has it.</summary>
    private static readonly string Static = Page.Replace("[Pageside.CSharp.Client] ", "");

    private const string Model = """
        namespace App;
        [Pageside.Page("Index")] public record Model(string Name);
        """;

    [Fact]
    public void A_page_becomes_JavaScript_in_the_app()
    {
        var result = Run(Page, Model);

        Assert.Empty(result.Diagnostics);
        var page = Code(result, "Pages_Index.Page.g.cs");
        Assert.Contains("DotNetPage(typeof(global::App.Model), typeof(global::Pageside.CSharp.Pages.Pages_Index))", page);
        Assert.Contains("$.start(data => Index$Page(data.model));", page);
    }

    [Fact]
    public void Only_what_the_page_reads_is_sent_to_the_browser()
    {
        var result = Run(Page, Model.Replace("string Name", "string Name, string Secret"));

        var page = Code(result, "Pages_Index.Page.g.cs");
        Assert.Contains("json.WritePropertyName(\"Name\")", page);
        Assert.DoesNotContain("Secret", page);
    }

    [Fact]
    public void What_only_the_head_has_is_not_for_the_browser()
    {
        var page = Page.Replace("<p>{model.Name}</p>",
            "<><Pageside.CSharp.Markup.Head><meta name=\"description\" content={model.Secret + System.DateTime.Now} /></Pageside.CSharp.Markup.Head><p>{model.Name}</p></>");
        var result = Run(page, Model.Replace("string Name", "string Name, string Secret"));

        Assert.Empty(result.Diagnostics);
        var code = Code(result, "Pages_Index.Page.g.cs");
        Assert.Contains("$.component(() => null)", code);
        Assert.DoesNotContain("description", code);
        Assert.DoesNotContain("Secret", code);
    }

    [Fact]
    public void The_title_can_not_be_in_the_head_element()
    {
        var page = Page.Replace("<p>{model.Name}</p>",
            "<Pageside.CSharp.Markup.Head><Pageside.CSharp.Markup.Title>{model.Name}</Pageside.CSharp.Markup.Title></Pageside.CSharp.Markup.Head>");

        var error = Assert.Single(Run(page, Model).Diagnostics);

        Assert.StartsWith("Put <Title> outside <Head>.", error.GetMessage());
        Assert.Equal(1, error.Location.GetLineSpan().StartLinePosition.Line);
    }

    [Fact]
    public void A_library_can_have_its_own_JavaScript()
    {
        var result = Run(Page.Replace("<p>", "<p {...Pageside.CSharp.Headless.Disclosure().Panel}>"), Model);

        Assert.Empty(result.Diagnostics);
        var page = Code(result, "Pages_Index.Page.g.cs");
        Assert.Contains("return (self.panel);", page);
        Assert.Contains("(\"headless\", typeof(global::Pageside.CSharp.Headless).Assembly)", page);
    }

    [Fact]
    public void What_the_browser_can_not_do_is_an_error_at_its_place()
    {
        var error = Assert.Single(Run(Page.Replace("{model.Name}", "{System.IO.File.ReadAllText(model.Name)}"), Model).Diagnostics);

        Assert.Equal("CSJSX003", error.Id);
        Assert.Contains("File.ReadAllText", error.GetMessage());
        Assert.Equal("/app/Pages/Index.csjsx", error.Location.GetLineSpan().Path);
        var column = Page.Split('\n')[1].IndexOf("{model.Name}") + 1;
        Assert.Equal(new(new(1, column), new(1, column + "System.IO.File.ReadAllText(model.Name)".Length)), error.Location.GetLineSpan().Span);
    }

    [Fact]
    public void A_page_can_not_wait_while_it_is_rendered()
    {
        var page = Page.Replace("=> <p>{model.Name}</p>;", """
            { Load(); return <p onclick={() => Load()}>{model.Name}</p>; }
            static async System.Threading.Tasks.Task Load() => await System.Threading.Tasks.Task.Delay(1);
            """);

        var error = Assert.Single(Run(page, Model).Diagnostics);

        Assert.Equal("'Load' is async, and a page can't wait while it is rendered. Call it in an event or in Effect.", error.GetMessage());
        Assert.Equal(1, error.Location.GetLineSpan().StartLinePosition.Line);
    }

    [Fact]
    public void Code_that_does_not_compile_is_left_to_the_compiler() =>
        Assert.Empty(Run(Page.Replace("model.Name", "model.Nmae"), Model).Diagnostics);

    [Fact]
    public void A_page_without_a_page_method_is_an_error()
    {
        var error = Assert.Single(Run(Page.Replace("Page(", "Show("), Model).Diagnostics);

        Assert.Equal("CSJSX002", error.Id);
        Assert.Contains("'public static View Page(App.Model model)'", error.GetMessage());
    }

    [Fact]
    public void A_view_model_for_a_page_that_is_not_there_is_an_error()
    {
        var code = Model + "\n[Pageside.Page(\"Idnex\")] public record Other(string Name);";

        var error = Assert.Single(Run(Page, code).Diagnostics);

        Assert.Equal("CSJSX002", error.Id);
        Assert.Equal("Pages/Idnex.csjsx is missing. It should show 'App.Other'.", error.GetMessage());
        Assert.Equal(new(new(2, 1), new(2, 23)), error.Location.GetLineSpan().Span);
        // Then the page can be in React.
        Assert.Empty(Run(Page, code, hasReact: true).Diagnostics);
    }

    // What the component shows stays as it was when the signal changes.
    [Theory]
    [InlineData("var x = n.Value * 2; return <p>{x}</p>;", "n.Value")]
    [InlineData("var x = 1; x += n.Value; var y = $\"{x}\"; return <p title={y}/>;", "n.Value")]
    [InlineData("var x = new[] { 1 }.Where(i => i > n.Value).ToList(); return <p>{x.Count}</p>;", "n.Value")]
    [InlineData("string x; if (n.Value > 1) x = \"a\"; else x = \"b\"; return <p>{x}</p>;", "n.Value")]
    [InlineData("var x = 0; foreach (var i in l.Value) { x += i; } return <p>{x}</p>;", "l.Value")]
    [InlineData("var x = n.Value; var m = Memo(() => x * 2); return <p>{m}</p>;", "n.Value")]
    [InlineData("var x = n.Value; return <Row n={x} />;", "n.Value")]
    [InlineData("if (n.Value > 1) return <b/>; return <p/>;", "n.Value")]
    [InlineData("return n.Value > 1 ? <b/> : <p/>;", "n.Value")]
    [InlineData("return Row(n.Value);", "n.Value")]
    [InlineData("return <p>{For(() => l.Value, i => { var x = i + n.Value; return <b>{x}</b>; })}</p>;", "n.Value")]
    [InlineData("var x = form.Message; return <p>{x}</p>;", "form.Message")]
    [InlineData("var x = rows.Rows.Count; return <p>{x}</p>;", "rows.Rows")]
    [InlineData("var x = rows.Rows[0].Index; return <p>{x}</p>;", "rows.Rows[0].Index")]
    [InlineData("View Now() { var x = n.Value; return <b>{x}</b>; } return <p><Now /></p>;", "n.Value")]
    public void A_signal_that_is_read_outside_the_markup_is_a_warning(string body, string read)
    {
        var (page, warnings) = Signals(body);

        var warning = Assert.Single(warnings);
        Assert.Equal("CSJSX005", warning.Id);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.StartsWith($"What is shown doesn't change when '{read}' does, since ", warning.GetMessage());
        Assert.Equal(read, page.Substring(warning.Location.SourceSpan.Start, warning.Location.SourceSpan.Length));
    }

    [Theory]
    [InlineData("<Row n={n.Value} />")]
    [InlineData("<Row n={n.Value * 2} />")]
    [InlineData("<Twice n={n.Value} />")]
    [InlineData("{n.Value > 1 ? <Row n={n.Value} /> : null}")]
    [InlineData("{For(() => l.Value, i => <Row n={i + n.Value} />)}")]
    public void A_component_that_is_given_what_a_signal_was_is_a_warning(string content)
    {
        var (_, warnings) = Signals($"return <div>{content}</div>;");

        Assert.Equal(
            $"'{(content.Contains("Twice") ? "Twice" : "Row")}' doesn't change when 'n.Value' does, since it only runs once. Give it the signal, or a Memo, and read that in its markup.",
            Assert.Single(warnings).GetMessage());
    }

    [Theory]
    [InlineData("return <p title={$\"{n.Value}\"} onclick={() => n.Value++}>{n.Value > 1 ? <b>{n}</b> : n.Value}</p>;")]
    [InlineData("var x = Memo(() => n.Value * 2); return <p>{x.Value}</p>;")]
    [InlineData("int Twice() => n.Value * 2; return <p>{Twice()}</p>;")]
    [InlineData("var x = new[] { 1 }.Where(i => i > n.Value); return <p>{x.Count()}</p>;")]
    // Something begins with it.
    [InlineData("var x = Signal(n.Value); return <p>{x}</p>;")]
    [InlineData("return <p><Edit n={n.Value} /></p>;")]
    [InlineData("return <p><Around n={n.Value} /></p>;")]
    // It isn't shown.
    [InlineData("var x = n.Value; return <p onclick={() => n.Value = x}/>;")]
    [InlineData("var x = n.Value; Effect(() => { if (n.Value > x) { x = n.Value; } }); return <p/>;")]
    [InlineData("n.Value = 1; return <p/>;")]
    // All of it is made again.
    [InlineData("View Now() { var x = n.Value; return <b>{x}</b>; } return <p>{Now()}</p>;")]
    [InlineData("return <p>{n.Value switch { 1 => <Row n={n.Value} />, _ => null }}</p>;")]
    // It is given the signal.
    [InlineData("return <p><Shows n={n} /></p>;")]
    public void A_signal_that_is_read_where_it_is_shown_is_fine(string body) => Assert.Empty(Signals(body).Warnings);

    private static (string Page, IReadOnlyList<Diagnostic> Warnings) Signals(string body)
    {
        var page = $$"""
            using System.Collections.Generic; using System.Linq; using Pageside.CSharp; using static Pageside.CSharp.Markup; using static Pageside.CSharp.Reactive;
            namespace App;
            public static class Index
            {
                [Client] public static View Page(Model model)
                {
                    var n = Signal(0);
                    var l = Signal(new List<int> { 1 });
                    var form = Form(model, "");
                    var rows = Form(new { Names = new List<string> { "a" } }, "").List(m => m.Names);
                    {{body}}
                }
                static View Row(int n) => <b>{n}</b>;
                static View Twice(int n) { var start = Signal(n); return <b>{start}{n}</b>; }
                static View Edit(int n) { var now = Signal(n); return <b onclick={() => now.Value++}>{now}</b>; }
                static View Around(int n) => <b><Edit n={n} /></b>;
                static View Shows(Signal<int> n) => <b>{n.Value}</b>;
            }
            """;
        return (page, [.. Run(page, Model).Diagnostics]);
    }

    [Fact]
    public void A_page_can_call_the_server_and_send_requests()
    {
        var page = Page.Replace("Model model)", "Model model, Actions actions, System.Net.Http.HttpClient http)")
            .Replace("<p>", "<p onclick={actions.Save} ondblclick={() => http.GetAsync(\"/\")}>");
        var result = Run(page, Model + "[Pageside.Server] public class Actions { public System.Threading.Tasks.Task Save() => null!; public System.Threading.Tasks.Task Other() => null!; }");

        Assert.Empty(result.Diagnostics);
        var code = Code(result, "Pages_Index.Page.g.cs");
        Assert.Contains("new(\"Index/Actions.Save\"", code);
        Assert.Contains("usesHttp: true", code);
        Assert.DoesNotContain("Other", code);
    }

    [Fact]
    public void A_page_with_a_form_gets_the_JavaScript_for_it()
    {
        var page = Page.Replace("Model model)", "Model model, Actions actions)")
            .Replace("<p>{model.Name}</p>", "<form {...Pageside.CSharp.Reactive.Form(model, \"\").Element(actions.Save)}></form>");
        var result = Run(page, Model + "[Pageside.Server] public class Actions { public System.Threading.Tasks.Task Save(Model model) => null!; }");

        Assert.Empty(result.Diagnostics);
        var code = Code(result, "Pages_Index.Page.g.cs");
        Assert.Contains(".element(Actions$Save)", code);
        Assert.Contains("(\"form\", typeof(global::Pageside.CSharp.Reactive).Assembly)", code);
    }

    [Theory]
    [InlineData("string name", "name")]
    [InlineData("Model other", "other")]
    [InlineData("ref System.Net.Http.HttpClient http", "http")]
    public void Other_parameters_than_those_are_errors(string parameter, string name)
    {
        var error = Assert.Single(Run(Page.Replace("Model model)", $"Model model, {parameter})"), Model).Diagnostics);

        Assert.Equal("CSJSX002", error.Id);
        Assert.Equal($"'{name}' must be an HttpClient or of a class marked [Server]. Everything else that a page needs is in its view model.", error.GetMessage());
        Assert.Equal(1, error.Location.GetLineSpan().StartLinePosition.Line);
    }

    [Fact]
    public void A_page_without_the_mark_has_no_JavaScript()
    {
        // The browser can't do this, but it doesn't have to.
        var result = Run(Static.Replace("{model.Name}", "{System.IO.File.ReadAllText(model.Name)}"), Model);

        Assert.Empty(result.Diagnostics);
        var page = Code(result, "Pages_Index.Page.g.cs");
        Assert.Contains("CsjsxPage<global::App.Model>(\"Index\")", page);
        Assert.DoesNotContain("Script", page);
        Assert.DoesNotContain(result.GeneratedTrees, t => t.ToString().Contains("DotNetIsland"));
    }

    [Fact]
    public void A_component_with_the_mark_gets_JavaScript_and_what_it_reads_of_its_arguments()
    {
        var result = Run(
            Static.Replace("<p>{model.Name}</p>", "<Search model={model} actions={actions} count={2} />").Replace("Model model)", "Model model, Actions actions)")
                .Replace("; }", "; [Pageside.CSharp.Client] static Pageside.CSharp.View Search(Model model, Actions actions, long count) => <p onclick={actions.Save}>{model.Name}{count}</p>; }"),
            Model.Replace("string Name", "string Name, string Secret") + "[Pageside.Server] public class Actions { public System.Threading.Tasks.Task Save() => null!; }");

        Assert.Empty(result.Diagnostics);
        var island = Code(result, "Pages_Index__Search.g.cs");
        Assert.Contains("DotNetIsland(typeof(global::Pageside.CSharp.Pages.Pages_Index__Search))", island);
        Assert.Contains("""$.island(\"Pages.Index.Search\", data => (net.setCulture(data.culture), Index$Search(data.values[0], undefined, BigInt(data.values[2]))));""", island);
        Assert.Contains("json.WritePropertyName(\"Name\")", island);
        Assert.Contains("new(\"Pages.Index.Search/Actions.Save\"", island);
        Assert.DoesNotContain("Secret", island);
        Assert.DoesNotContain("Script", Code(result, "Pages_Index.Page.g.cs"));
        // The page tells that it is one.
        Assert.Contains("""
            => global::Pageside.CSharp.Server.IsStatic ? global::Pageside.CSharp.Server.Island("Pages.Index.Search", () => Search(model, actions, count), model, actions, count) :
            """, Code(result, "Pages_Index.g.cs"));
    }

    [Theory]
    [InlineData("<p onclick={() => { }}>{model.Name}</p>", "An event")]
    [InlineData("<p>{Pageside.CSharp.Reactive.Signal(1)}</p>", "'Signal'")]
    [InlineData("<Part />", "'Signal'")]
    [InlineData("<p {...Pageside.CSharp.Headless.Disclosure().Panel}>{model.Name}</p>", "'Disclosure'")]
    public void What_needs_the_browser_is_an_error_in_the_rest_of_the_page(string content, string what)
    {
        var page = Static.Replace("<p>{model.Name}</p>", content)
            .Replace("; }", "; static Pageside.CSharp.View Part() => <p>{Pageside.CSharp.Reactive.Signal(1).Value}</p>; }");

        var error = Assert.Single(Run(page, Model).Diagnostics);

        Assert.Equal("CSJSX004", error.Id);
        Assert.StartsWith($"{what} needs JavaScript, and the browser gets none for this. Mark the component with [Client]", error.GetMessage());
        Assert.Equal("/app/Pages/Index.csjsx", error.Location.GetLineSpan().Path);
        Assert.Equal(1, error.Location.GetLineSpan().StartLinePosition.Line);
    }

    [Fact]
    public void The_server_is_not_called_while_a_page_is_rendered()
    {
        var page = Static.Replace("Model model)", "Model model, System.Net.Http.HttpClient http)").Replace("{model.Name}", "{http.GetStringAsync(\"/\").Result}");

        var error = Assert.Single(Run(page, Model).Diagnostics);

        Assert.Equal("'GetStringAsync' can't be called while the page is rendered. Put what the page shows in its view model.", error.GetMessage());
    }

    [Theory]
    [InlineData("static Pageside.CSharp.View Part(System.Action run)", "'System.Action' can't be sent to the browser.")]
    [InlineData("static Pageside.CSharp.View Part(Pageside.CSharp.View children)", "'Pageside.CSharp.View' can't be sent to the browser.")]
    [InlineData("static Pageside.CSharp.View Part(Pageside.CSharp.Signal<int> count)", "'Pageside.CSharp.Signal<int>' can't be sent to the browser.")]
    [InlineData("static Pageside.CSharp.View Part<T>(T value)", "'Part' can't be generic, since it is marked [Client].")]
    [InlineData("static Pageside.CSharp.View Part(ref int value)", "'Part' can't have ref parameters, since it is marked [Client].")]
    [InlineData("static string Part()", "'Part' must be static and return a View, since it is marked [Client].")]
    public void A_component_with_the_mark_is_only_given_data(string part, string message)
    {
        var error = Assert.Single(Run(Static.Replace("; }", $"; [Pageside.CSharp.Client] {part} => null!; }}"), Model).Diagnostics);

        Assert.Equal("CSJSX003", error.Id);
        Assert.Equal(message, error.GetMessage());
        Assert.Equal(1, error.Location.GetLineSpan().StartLinePosition.Line);
    }

    [Fact]
    public void Invalid_markup_is_an_error_at_its_place()
    {
        var error = Assert.Single(Run(Page.Replace("</p>", "</b>"), Model).Diagnostics);

        Assert.Equal("CSJSX001", error.Id);
        Assert.Equal("/app/Pages/Index.csjsx", error.Location.GetLineSpan().Path);
        Assert.Equal(1, error.Location.GetLineSpan().StartLinePosition.Line);
    }

    private static string Code(GeneratorDriverRunResult result, string file) =>
        Assert.Single(result.GeneratedTrees, t => t.FilePath.EndsWith(file)).ToString();

    private static GeneratorDriverRunResult Run(string page, string code, bool hasReact = false)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(path => hasReact || Path.GetFileName(path) != "Pageside.JavaScript.dll")
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "App", [CSharpSyntaxTree.ParseText(code)], references, new(OutputKind.DynamicallyLinkedLibrary));
        return CSharpGeneratorDriver
            .Create([new CsjsxGenerator().AsSourceGenerator()], [new PageFile(page)], optionsProvider: new ProjectOptions())
            .RunGenerators(compilation)
            .GetRunResult();
    }

    private sealed class PageFile(string text) : AdditionalText
    {
        public override string Path => "/app/Pages/Index.csjsx";

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text, Encoding.UTF8);
    }

    private sealed class ProjectOptions : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Options();
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;
    }

    private sealed class Options : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            value = "/app/";
            return key == "build_property.ProjectDir";
        }
    }
}
