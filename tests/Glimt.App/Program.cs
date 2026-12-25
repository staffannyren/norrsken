using System.Text.Json;
using System.Text.Json.Serialization;
using GlimtApp;
using Metano.Annotations;
using Norrsken;

// Pages with all kinds of markup, to see that the browser and the server agree on them.

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddNorrsken();

var app = builder.Build();
app.UseNorrsken();
app.MapPage("/cases", () => new CasesModel("Åsa & \"Bo\" <b>", null, 12, true, ["a", "<b>", "c&d"]));
app.MapPage("/table", (int rows) => new TableModel([.. Enumerable.Range(1, rows).Select(i => new Item(i, $"Kund & {i}"))]));
app.MapPage("/changes", () => new ChangesModel("a,b,c"));
app.Run();

namespace GlimtApp
{
    [Transpile, Page("Cases")]
    public record CasesModel(string Name, string? Missing, int Count, bool Yes, IReadOnlyList<string> Words);

    [Transpile]
    public record Item(int Id, string Name);

    [Transpile, Page("Table")]
    public record TableModel(IReadOnlyList<Item> Items);

    [Transpile, Page("Changes")]
    public record ChangesModel(string Items);

    [Transpile]
    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(CasesModel)), JsonSerializable(typeof(TableModel)), JsonSerializable(typeof(ChangesModel))]
    public partial class PageJson : JsonSerializerContext;
}
