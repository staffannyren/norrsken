using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Host.Mef;
using Microsoft.CodeAnalysis.Text;

namespace Norrsken.Glimt.Editor.Tests;

public class EditorHandlerTests
{
    private const string PagePath = "/app/Pages/Index.csjsx";
    private const string OtherPath = "/app/Other.csjsx";
    private const string ModelPath = "/app/Model.cs";
    private const string CodePath = "/app/Start.cs";

    private const string Model = """
        namespace App;

        /// <param name="Customer">Who it is for.</param>
        public record Order(string Customer, int Total);
        public record Orders(List<Order> Rows);
        """;

    private const string Code = """
        namespace App;

        public static class Start
        {
            public static View Show(Order order) => Index.Line(order);
        }
        """;

    private const string Other = """
        namespace App;

        public static class Other
        {
            public static View Card(string title, View children) => <section><h2>{title}</h2>{children}</section>;
            public static View Last(Order order) => <Index.Line order={order} />;
        }
        """;

    private const string Page = """
        using static App.Other;

        namespace App;

        public static class Index
        {
            public static View Page(Orders model)
            {
                var filter = Signal("");
                var count = model.Rows.Count;

                return <main>
                    <h1>Orders</h1>
                    <input value={filter} oninput={e => filter.Value = e.Value} />
                    <p title="x">{count} orders</p>
                    <Card title="All"><b>{count}</b></Card>
                    {For(() => model.Rows, order => <Line order={order} isLarge />)}
                </main>;
            }

            /// <summary>An order.</summary>
            public static View Line(Order order, bool isLarge = false, string label = "", int level = 1) =>
                <div class={isLarge ? "large" : "small"}>{order.Customer}{label}{level}</div>;
        }
        """;

    private static readonly Solution s_solution = CreateSolution();

    [Theory]
    // C# in a hole, as it is and when the rest isn't written.
    [InlineData("<p title=\"x\">{count} orders</p>", "<p>{filter.$$}</p>", "Value")]
    [InlineData("<p title=\"x\">{count} orders</p>", "<p>{filter.$$", "Value")]
    [InlineData("<p title=\"x\">{count} orders</p>", "<p>{$$}</p>", "count, filter, model")]
    [InlineData("e => filter.Value = e.Value}", "e => filter.Value = e.$$}", "Value, Checked")]
    [InlineData("<Line order={order} isLarge />", "<Line order={order.$$} />", "Customer, Total")]
    [InlineData("<Line order={order} isLarge />", "<Line order={order.$$", "Customer, Total")]
    // C# around the markup.
    [InlineData("var count = model.Rows.Count;", "var count = model.$$", "Rows")]
    // Components, and what can be given to them.
    [InlineData("<h1>Orders</h1>", "<$$", "Card, Line, Title")]
    [InlineData("<h1>Orders</h1>", "<C$$", "Card, Line, Title")]
    [InlineData("<h1>Orders</h1>", "<Other.$$", "Card, Last")]
    [InlineData("<Line order={order} isLarge />", "<Line $$", "order, isLarge, label, level")]
    [InlineData("<Line order={order} isLarge />", "<Line order={order} $$ />", "isLarge, label, level")]
    [InlineData("<Line order={order} isLarge />", "<Index.Line $$ />", "order, isLarge, label, level")]
    // The end of an element.
    [InlineData("</main>", "</$$", "main")]
    [InlineData("</Card>", "</$$", "Card")]
    public async Task Suggests_what_can_be_written(string old, string typed, string expected)
    {
        var labels = await SuggestAsync(old, typed);

        Assert.Empty(expected.Split(", ").Except(labels.Select(i => i.Label)));
    }

    [Theory]
    // Nothing is suggested in text, and components only where they can be.
    [InlineData("<h1>Orders</h1>", "<h1>Or$$</h1>")]
    [InlineData("<p title=\"x\">", "<p $$>")]
    [InlineData("<Card title=\"All\">", "<Card title=\"$$\">")]
    public async Task Suggests_nothing_of_its_own_elsewhere(string old, string typed) => Assert.Empty(await SuggestAsync(old, typed));

    [Fact]
    public async Task A_parameter_is_written_with_a_place_for_its_value() =>
        Assert.Equal(
            "order={…} isLarge… label=\"…\" level={…}",
            string.Join(" ", (await SuggestAsync("<Line order={order} isLarge />", "<Line $$")).Select(s => $"{s.Text}…{s.After}")));

    [Theory]
    [InlineData("<p title=\"x\">", "<p $$>", "<p >")]
    [InlineData("<h1>Orders</h1>", "<$$", "<")]
    [InlineData("<h1>Orders</h1>", "<a class={count} href=\"$$\">b</a>", "<a class=\"     \" href=\"\"> </a>")]
    public async Task An_element_is_suggested_from_HTML_without_the_rest(string old, string typed, string expected)
    {
        var (source, position) = Type(old, typed);
        var answer = await AskAsync<Suggestions>("completion", source, position);

        Assert.Equal(source.Length, answer!.Html!.Length);
        Assert.Contains(expected, answer.Html);
        Assert.DoesNotContain("count", answer.Html);
        Assert.DoesNotContain("namespace", answer.Html);
    }

    [Fact]
    public async Task Only_some_characters_give_suggestions_by_themselves()
    {
        var (source, position) = Type("<p title=\"x\">{count} orders</p>", "<p>{count $$}</p>");
        Assert.Null(await AskAsync<Suggestions>("completion", source, position, typed: ' '));

        (source, position) = Type("<p title=\"x\">{count} orders</p>", "<p>{filter.$$}</p>");
        Assert.NotNull(await AskAsync<Suggestions>("completion", source, position, typed: '.'));
    }

    [Fact]
    public async Task Describes_a_suggestion()
    {
        var (source, position) = Type("<h1>Orders</h1>", "<h1>{model.Rows[0].$$}</h1>");
        await AskAsync<Suggestions>("completion", source, position);

        Assert.Equal("string Order.Customer { get; init; }\nWho it is for.", (await AskAsync<string>("description", source, position, name: "Customer"))!.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task Finds_nothing_wrong_when_nothing_is() => Assert.Empty(await ProblemsAsync(Page));

    [Theory]
    [InlineData("{count} orders", "{cuont} orders", "15:27 cuont CS0103 The name 'cuont' does not exist in the current context")]
    [InlineData("<Line order={order} isLarge />", "<Line />", "17:46 Line CS7036 There is no argument given that corresponds to the required parameter 'order' of 'Index.Line(Order, bool, string, int)'")]
    [InlineData("</h1>", "</h2>", "13:23 </h2 GLIMT001 Expected </h1> but found </h2>.")]
    [InlineData("{count} orders", "{System.IO.File.ReadAllText(\"a\")}", "15:27 System.IO.File.ReadAllText(\"a\") GLIMT003 'System.IO.File.ReadAllText(string)' isn't available in the browser.")]
    // Someone is about to write in it.
    [InlineData("{count} orders", "{} orders", "")]
    // Both kinds at once.
    [InlineData("<h1>Orders</h1>", "<h1>{cuont}</h2>", "13:24 </h2 GLIMT001 Expected </h1> but found </h2>.|13:18 cuont CS0103 The name 'cuont' does not exist in the current context")]
    public async Task Finds_what_is_wrong(string old, string typed, string expected) =>
        Assert.Equal(expected, string.Join("|", await ProblemsAsync(Page.Replace(old, typed))));

    [Theory]
    [InlineData("{cou$$nt} orders", "(local variable) int count", "")]
    [InlineData("order={order} isLarge", "(parameter) Order order", "")]
    [InlineData("<Li$$ne order", "View Index.Line(Order order, [bool isLarge = false], [string label = \"\"], [int level = 1])", "An order.")]
    [InlineData("order={ord$$er}", "(parameter) Order order", "")]
    [InlineData("</Ca$$rd>", "View Other.Card(string title, View children)", "")]
    public async Task Describes_what_a_name_is(string marked, string code, string text)
    {
        var position = marked.Contains("$$") ? At(marked) : At(marked.Insert(marked.IndexOf('{') + 1, "$$"));
        var answer = await AskAsync<JsonElement>("hover", Page, position);

        Assert.Equal(code, answer.GetProperty("code").GetString());
        Assert.Equal(text, answer.GetProperty("text").GetString());
    }

    [Theory]
    [InlineData("{cou$$nt} orders", "/app/Pages/Index.csjsx 10:13 count")]
    [InlineData("<Ca$$rd", "/app/Other.csjsx 5:24 Card")]
    [InlineData("</Ca$$rd", "/app/Other.csjsx 5:24 Card")]
    [InlineData("<Card tit$$le", "/app/Other.csjsx 5:36 title")]
    [InlineData("{order.Cust$$omer}", "/app/Model.cs 4:28 Customer")]
    [InlineData("Signal$$(\"\")", "")]
    [InlineData("<h$$1>", "")]
    public async Task Goes_to_where_a_name_is_declared(string marked, string expected) =>
        Assert.Equal(expected, Text(await AskAsync<Place[]>("definition", Page, At(marked))));

    [Fact]
    public async Task Finds_where_a_name_is_used() =>
        Assert.Equal(
            "/app/Pages/Index.csjsx 22:24 Line|/app/Other.csjsx 6:52 Line|/app/Pages/Index.csjsx 17:46 Line|/app/Start.cs 5:51 Line".Split('|').Order(),
            Text(await AskAsync<Place[]>("references", Page, At("<Li$$ne order"))).Split('|').Order());

    [Theory]
    [InlineData("<Ca$$rd", "Box", "<Box title=\"All\"><b>{count}</b></Box>")]
    [InlineData("</Ca$$rd", "Box", "<Box title=\"All\"><b>{count}</b></Box>")]
    [InlineData("is$$Large />", "isBig", "<Line order={order} isBig />")]
    [InlineData("{cou$$nt} orders", "number", "<p title=\"x\">{number} orders</p>")]
    public async Task Changes_a_name_everywhere(string marked, string name, string expected)
    {
        var files = await RenameAsync(marked, name);

        Assert.Contains(expected, files[PagePath]);
        // It is still right.
        Assert.Empty(await ProblemsAsync(files[PagePath], files[OtherPath]));
    }

    [Fact]
    public async Task Changes_a_name_in_other_files_too()
    {
        var files = await RenameAsync("{order.Cust$$omer}", "Buyer");

        Assert.Contains("Order(string Buyer, int Total)", files[ModelPath]);
        Assert.Contains("{order.Buyer}", files[PagePath]);
        Assert.Contains("<Index.Row order={order} />", (await RenameAsync("<Li$$ne order", "Row"))[OtherPath]);
    }

    [Theory]
    [InlineData("{cou$$nt} orders", "count")]
    [InlineData("{count$$} orders", "count")]
    [InlineData("</Ca$$rd", "Card")]
    [InlineData("Sig$$nal(\"\")", null)]
    [InlineData("<h$$1>", null)]
    [InlineData("Ord$$ers</h1>", null)]
    public async Task Knows_what_can_change_name(string marked, string? expected)
    {
        var span = await AskAsync<LinePositionSpan?>("name", Page, At(marked));

        Assert.Equal(expected, span is { } name ? Read(Page, name) : null);
    }

    [Theory]
    [InlineData(CodePath, Code, "Index.Li$$ne", "/app/Pages/Index.csjsx 22:24 Line")]
    [InlineData(ModelPath, Model, "string Cust$$omer", "/app/Model.cs 4:28 Customer")]
    public async Task Goes_from_a_CSharp_file_to_where_a_name_is_declared(string path, string source, string marked, string expected) =>
        Assert.Equal(expected, Text(await AskAsync<Place[]>("definition", source, At(marked, source), path: path)));

    [Fact]
    public async Task Finds_where_a_name_from_a_CSharp_file_is_used()
    {
        var places = await AskAsync<Place[]>("references", Model, At("string Cust$$omer", Model), path: ModelPath);

        Assert.Equal("/app/Pages/Index.csjsx 23:57 Customer", Text([.. places!.Where(p => p.Path.EndsWith(".csjsx"))]));
    }

    [Fact]
    public async Task Changes_a_name_from_a_CSharp_file_everywhere()
    {
        var files = await RenameAsync("string Cust$$omer", "Buyer", ModelPath, Model);

        Assert.Contains("Order(string Buyer, int Total)", files[ModelPath]);
        Assert.Contains("{order.Buyer}", files[PagePath]);

        files = await RenameAsync("Index.Li$$ne", "Row", CodePath, Code);

        Assert.Contains("Index.Row(order)", files[CodePath]);
        Assert.Contains("<Row order={order} isLarge />", files[PagePath]);
        Assert.Contains("<Index.Row order={order} />", files[OtherPath]);
    }

    [Theory]
    [InlineData(ModelPath, Model, "string Cust$$omer", "Customer")]
    [InlineData(CodePath, Code, "Index.Line$$", "Line")]
    // The C# server can do these by itself.
    [InlineData(ModelPath, Model, "int Tot$$al", null)]
    [InlineData(CodePath, Code, "Sh$$ow", null)]
    public async Task Only_changes_names_that_pages_have_in_a_CSharp_file(string path, string source, string marked, string? expected)
    {
        var span = await AskAsync<LinePositionSpan?>("name", source, At(marked, source), path: path);

        Assert.Equal(expected, span is { } name ? Read(source, name) : null);
    }

    [Fact]
    public async Task Says_when_a_file_is_not_in_a_project()
    {
        var answer = JsonSerializer.SerializeToElement(
            await EditorHandler.AnswerAsync(new("problems", "/elsewhere/A.csjsx", []), s_solution, TestContext.Current.CancellationToken), JsonSerializerOptions.Web);

        Assert.False(answer.GetProperty("isLoaded").GetBoolean());
    }

    /// <summary>Every question everywhere in a page, and after everything that someone may have written of it.</summary>
    [Fact]
    public async Task Always_has_an_answer()
    {
        for (var i = 0; i <= Page.Length; i += 13)
        {
            foreach (var kind in new[] { "hover", "definition", "references", "name", "completion" })
            {
                await AskAsync<JsonElement>(kind, Page, i);
            }

            await AskAsync<JsonElement>("completion", Page[..i], i);
            await AskAsync<JsonElement>("problems", Page[..i], i);
        }
    }

    private static (string Source, int Position) Type(string old, string typed)
    {
        var marked = Page.Replace(old, typed);
        return (marked.Replace("$$", ""), marked.IndexOf("$$", StringComparison.Ordinal));
    }

    private static int At(string marked, string source = Page)
    {
        var start = source.IndexOf(marked.Replace("$$", ""), StringComparison.Ordinal);
        Assert.True(start >= 0);
        return start + marked.IndexOf("$$", StringComparison.Ordinal);
    }

    private static async Task<IReadOnlyList<Suggestion>> SuggestAsync(string old, string typed)
    {
        var (source, position) = Type(old, typed);
        return (await AskAsync<Suggestions>("completion", source, position))?.Items ?? [];
    }

    private static async Task<string[]> ProblemsAsync(string source, string? other = null) =>
        [.. (await AskAsync<Problem[]>("problems", source, 0, other: other))!.Select(p =>
            $"{p.Span.Start.Line + 1}:{p.Span.Start.Character + 1} {Read(source, p.Span)} {p.Id} {p.Message}")];

    private static async Task<Dictionary<string, string>> RenameAsync(string marked, string name, string path = PagePath, string source = Page)
    {
        var files = new Dictionary<string, string> { [PagePath] = Page, [OtherPath] = Other, [ModelPath] = Model, [CodePath] = Code };
        foreach (var edits in (await AskAsync<Edit[]>("rename", source, At(marked, source), name: name, path: path))!.GroupBy(e => e.Path))
        {
            var text = SourceText.From(files[edits.Key]);
            files[edits.Key] = text.WithChanges(edits.Select(e => new TextChange(text.Lines.GetTextSpan(e.Span), e.Text)).OrderBy(c => c.Span)).ToString();
        }

        return files;
    }

    private static string Text(Place[]? places) => string.Join("|", places!.Select(p =>
        $"{p.Path} {p.Span.Start.Line + 1}:{p.Span.Start.Character + 1} {Read(p.Path switch { PagePath => Page, OtherPath => Other, CodePath => Code, _ => Model }, p.Span)}"));

    private static string Read(string source, LinePositionSpan span)
    {
        var text = SourceText.From(source);
        return text.ToString(text.Lines.GetTextSpan(span));
    }

    /// <summary>Asks as an editor does, with a page that isn't saved.</summary>
    private static async Task<T?> AskAsync<T>(
        string kind, string source, int position, char? typed = null, string? name = null, string? other = null, string path = PagePath)
    {
        var place = SourceText.From(source).Lines.GetLinePosition(position);
        var open = new Dictionary<string, string> { [PagePath] = path == PagePath ? source : Page, [OtherPath] = other ?? Other };
        var answer = await EditorHandler.AnswerAsync(
            new(kind, path, open, place.Line, place.Character, typed, name), s_solution, TestContext.Current.CancellationToken);
        return JsonSerializer.SerializeToElement(answer, JsonSerializerOptions.Web).GetProperty("answer").Deserialize<T>(s_json);
    }

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web) { Converters = { new SpanReader() } };

    private sealed class SpanReader : JsonConverter<LinePositionSpan>
    {
        public override LinePositionSpan Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var span = JsonElement.ParseValue(ref reader);
            return new(Place("start"), Place("end"));

            LinePosition Place(string name) =>
                new(span.GetProperty(name).GetProperty("line").GetInt32(), span.GetProperty(name).GetProperty("character").GetInt32());
        }

        public override void Write(Utf8JsonWriter writer, LinePositionSpan span, JsonSerializerOptions options) => throw new NotSupportedException();
    }

    private static Solution CreateSolution()
    {
        var workspace = new AdhocWorkspace(MefHostServices.Create(
            [.. MefHostServices.DefaultAssemblies, typeof(Microsoft.CodeAnalysis.Completion.CompletionService).Assembly, System.Reflection.Assembly.Load("Microsoft.CodeAnalysis.CSharp.Features")]));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        // Another app has the same model.
        var solution = AddProject(workspace.CurrentSolution, "Another").Solution;
        return AddProject(solution, "App")
            .AddDocument("Start.cs", Code, filePath: CodePath).Project
            // As they were saved last, which isn't what the questions are about.
            .AddAdditionalDocument("Index.csjsx", "", filePath: PagePath).Project
            .AddAdditionalDocument("Other.csjsx", "", filePath: OtherPath).Project.Solution;

        Project AddProject(Solution solution, string name) => solution.AddProject(name, name, LanguageNames.CSharp)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable))
            .WithMetadataReferences(references.Select(path => MetadataReference.CreateFromFile(path)))
            .AddDocument("Usings.cs", """
                global using System; global using System.Collections.Generic; global using System.Linq;
                global using Norrsken.Glimt; global using static Norrsken.Glimt.Markup; global using static Norrsken.Glimt.Reactive;
                """, filePath: "/app/Usings.cs").Project
            .AddDocument("Model.cs", Model, filePath: ModelPath).Project;
    }
}
