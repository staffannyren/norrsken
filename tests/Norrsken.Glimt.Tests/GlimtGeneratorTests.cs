using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Norrsken.Glimt.Generator;

namespace Norrsken.Glimt.Tests;

public class GlimtGeneratorTests
{
    private const string Page = """
        namespace App;
        public static class Index { public static Norrsken.Glimt.View Page(Model model) => <p>{model.Name}</p>; }
        """;

    private const string Model = """
        namespace App;
        [Norrsken.Page("Index")] public record Model(string Name);
        """;

    [Fact]
    public void A_page_becomes_JavaScript_in_the_app()
    {
        var result = Run(Page, Model);

        Assert.Empty(result.Diagnostics);
        var page = Assert.Single(result.GeneratedTrees, t => t.FilePath.EndsWith("Pages_Index.Page.g.cs")).ToString();
        Assert.Contains("DotNetPage(typeof(global::App.Model), typeof(global::Norrsken.Glimt.Pages.Pages_Index))", page);
        Assert.Contains("$.start(data => Index$Page(data.model));", page);
    }

    [Fact]
    public void Only_what_the_page_reads_is_sent_to_the_browser()
    {
        var result = Run(Page, Model.Replace("string Name", "string Name, string Secret"));

        var page = Assert.Single(result.GeneratedTrees, t => t.FilePath.EndsWith("Pages_Index.Page.g.cs")).ToString();
        Assert.Contains("json.WritePropertyName(\"Name\")", page);
        Assert.DoesNotContain("Secret", page);
    }

    [Fact]
    public void A_library_can_have_its_own_JavaScript()
    {
        var result = Run(Page.Replace("<p>", "<p {...Norrsken.Glimt.Headless.Disclosure().Panel}>"), Model);

        Assert.Empty(result.Diagnostics);
        var page = Assert.Single(result.GeneratedTrees, t => t.FilePath.EndsWith("Pages_Index.Page.g.cs")).ToString();
        Assert.Contains("return (self.panel);", page);
        Assert.Contains("(\"headless\", typeof(global::Norrsken.Glimt.Headless).Assembly)", page);
    }

    [Fact]
    public void What_the_browser_can_not_do_is_an_error_at_its_place()
    {
        var error = Assert.Single(Run(Page.Replace("{model.Name}", "{System.IO.File.ReadAllText(model.Name)}"), Model).Diagnostics);

        Assert.Equal("GLIMT003", error.Id);
        Assert.Contains("File.ReadAllText", error.GetMessage());
        Assert.Equal("/app/Pages/Index.csjsx", error.Location.GetLineSpan().Path);
        Assert.Equal(1, error.Location.GetLineSpan().StartLinePosition.Line);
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

        Assert.Equal("GLIMT002", error.Id);
        Assert.Contains("'public static View Page(App.Model model)'", error.GetMessage());
    }

    [Fact]
    public void Invalid_markup_is_an_error_at_its_place()
    {
        var error = Assert.Single(Run(Page.Replace("</p>", "</b>"), Model).Diagnostics);

        Assert.Equal("GLIMT001", error.Id);
        Assert.Equal("/app/Pages/Index.csjsx", error.Location.GetLineSpan().Path);
        Assert.Equal(1, error.Location.GetLineSpan().StartLinePosition.Line);
    }

    private static GeneratorDriverRunResult Run(string page, string code)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "App", [CSharpSyntaxTree.ParseText(code)], references, new(OutputKind.DynamicallyLinkedLibrary));
        return CSharpGeneratorDriver
            .Create([new GlimtGenerator().AsSourceGenerator()], [new PageFile(page)], optionsProvider: new ProjectOptions())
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
