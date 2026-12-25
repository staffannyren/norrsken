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

    private const string Json = """
        [System.Text.Json.Serialization.JsonSerializable(typeof(App.Model))]
        public partial class PageJson : System.Text.Json.Serialization.JsonSerializerContext;
        """;

    [Fact]
    public void A_page_gets_an_entry_that_reads_its_view_model()
    {
        var result = Run(Page, Model + Json.Insert(0, "\n"));

        Assert.Empty(result.Diagnostics);
        var entry = Assert.Single(result.GeneratedTrees, t => t.FilePath.EndsWith("Pages_Index.Entry.g.cs")).ToString();
        Assert.Contains("App.Index.Page(", entry);
        Assert.Contains("PageJson.Default.Model", entry);
        var server = Assert.Single(result.GeneratedTrees, t => t.FilePath.EndsWith("Pages_Index.Server.g.cs")).ToString();
        Assert.Contains("DotNetPage(typeof(global::App.Model)", server);
    }

    [Fact]
    public void A_view_model_that_the_browser_can_not_read_is_an_error()
    {
        var error = Assert.Single(Run(Page, Model).Diagnostics);

        Assert.Equal("GLIMT003", error.Id);
        Assert.Contains("[JsonSerializable(typeof(App.Model))]", error.GetMessage());
    }

    [Fact]
    public void A_page_without_a_page_method_is_an_error()
    {
        var error = Assert.Single(Run(Page.Replace("Page(", "Show("), Model + "\n" + Json).Diagnostics);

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
