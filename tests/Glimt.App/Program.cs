using System.Text.Json;
using System.Text.Json.Serialization;
using GlimtApp;
using Metano.Annotations;
using Norrsken;

// Pages with all kinds of markup, to compare what .NET and V8 make of them. The setting Renderer chooses which.

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddNorrsken(options => options.UseV8 = builder.Configuration["Renderer"] == "V8");

var app = builder.Build();
app.UseNorrsken();
app.MapPage("/cases", () => new CasesModel("Åsa & \"Bo\" <b>", null, 12, true, ["a", "<b>", "c&d"]));
app.MapPage("/table", (int rows) => new TableModel([.. Enumerable.Range(1, rows).Select(i => new Item(i, $"Kund & {i}"))]));
app.MapPage("/npm", () => new NpmModel("Hem"));
app.Run();

namespace GlimtApp
{
    [Transpile, Page("Cases")]
    public record CasesModel(string Name, string? Missing, int Count, bool Yes, IReadOnlyList<string> Words);

    [Transpile]
    public record Item(int Id, string Name);

    [Transpile, Page("Table")]
    public record TableModel(IReadOnlyList<Item> Items);

    [Transpile, Page("Npm", UseV8 = true)]
    public record NpmModel(string Label);

    [Transpile]
    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(CasesModel)), JsonSerializable(typeof(TableModel)), JsonSerializable(typeof(NpmModel))]
    public partial class PageJson : JsonSerializerContext;
}
