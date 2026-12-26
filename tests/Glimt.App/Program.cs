using GlimtApp;
using Norrsken;

// Pages with all kinds of markup, to see that the browser and the server agree on them.

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddNorrsken();

var app = builder.Build();
app.UseNorrsken();
app.MapPage("/cases", () => new CasesModel("Åsa & \"Bo\" <b>", null, 12, true, ["a", "<b>", "c&d"]));
app.MapPage("/table", (int rows) => new TableModel([.. Enumerable.Range(1, rows).Select(i => new Item(i, $"Kund & {i}"))]));
app.MapPage("/changes", () => new ChangesModel("a,b,c"));
app.MapPage("/waiting", () => new WaitingModel("Search"));
app.MapGet("/search", (string text) => text == "bad" ? Results.StatusCode(500) : Results.Text($"Found {text}"));
app.Run();

namespace GlimtApp
{
    [Page("Cases")]
    public record CasesModel(string Name, string? Missing, int Count, bool Yes, IReadOnlyList<string> Words);

    public record Item(int Id, string Name);

    [Page("Table")]
    public record TableModel(IReadOnlyList<Item> Items);

    [Page("Changes")]
    public record ChangesModel(string Items);

    [Page("Waiting")]
    public record WaitingModel(string Title);
}
