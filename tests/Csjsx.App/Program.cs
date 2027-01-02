using System.Security.Claims;
using CsjsxApp;
using Microsoft.AspNetCore.DataProtection;
using Pageside;

// Pages with all kinds of markup, to see that the browser and the server agree on them.

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddPageside();
builder.Services.AddSingleton<Stock>();
builder.Services.AddAuthentication("Cookies").AddCookie();
builder.Services.AddAuthorization();
// Otherwise the keys for cookies are saved on the computer.
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();

var app = builder.Build();
app.UsePageside();
app.UseAuthentication();
app.UseAuthorization();
app.MapServerCalls();
app.MapBrowserErrors();
app.MapGet("/log-in", () => Results.SignIn(new(new ClaimsIdentity([new(ClaimTypes.Name, "Åsa")], "Cookies"))));
app.MapGet("/api/goods", (Stock stock) => stock.Goods);
app.MapPost("/api/goods", (Line line) => Results.Created("/api/goods/7", line with { Count = line.Count + 1 }));
app.MapPost("/api/fields", (Everything everything) => Results.ValidationProblem(new Dictionary<string, string[]> { ["price"] = [$"Not {everything.Price}."] }));
app.MapPage("/cases", () => new CasesModel("Åsa & \"Bo\" <b>", null, 12, true, ["a", "<b>", "c&d"]));
app.MapPage("/table", (int rows) => new TableModel([.. Enumerable.Range(1, rows).Select(i => new Item(i, $"Kund & {i}"))]));
app.MapPage("/changes", () => new ChangesModel("a,b,c"));
app.MapPage("/calls", () => new CallsModel("Calls"));
app.MapPage("/fields", (string? start) => new FieldsModel(start == "empty" ? new() : Everything.Example));
app.MapPage("/choices", () => new ChoicesModel(["Åsa", "Two words", "100%"]));
app.MapPage("/delivery", () => new DeliveryModel(
    new(new("Storgatan 1", "Umeå"), [new(1, "One", 1, Shelf.Top, []), new(2, "Two", 2, Shelf.Bottom, ["a", "b"]), new(3, "Three", 3, Shelf.Top, [])])));
app.MapPage("/upload", () => new UploadModel(new("", null, [], [])));
app.MapPage("/waiting", () => new WaitingModel("Search"));
app.MapPage("/islands", () => new IslandsModel([new(1, "One"), new(2, "Two")]));
app.MapPage("/texts", (HttpContext context) => new TextsModel(
    "</Style></sCript><!--<script><img class=got>",
    "<p id='pageside-props'>{}</p><p id='pageside-islands'>{}</p>",
    ["javascript:alert(1)", " \u0001\n JaVa\tScr\nipt\n:alert(\"&\")", "/orders?a=1&b=javascript:", "javascript.html", "#javascript:", "unsafe:x"],
    context.GetCspNonce()));
app.MapGet("/search", (string text) => text == "bad" ? Results.StatusCode(500) : Results.Text($"Found {text}"));
app.Run();

namespace CsjsxApp
{
    [Page("Cases")]
    public record CasesModel(string Name, string? Missing, int Count, bool Yes, IReadOnlyList<string> Words);

    public record Item(int Id, string Name);

    [Page("Table")]
    public record TableModel(IReadOnlyList<Item> Items);

    [Page("Changes")]
    public record ChangesModel(string Items);

    [Page("Calls")]
    public record CallsModel(string Title);

    [Page("Fields")]
    public record FieldsModel(Everything Start);

    [Page("Choices")]
    public record ChoicesModel(IReadOnlyList<string> Names);

    [Page("Delivery")]
    public record DeliveryModel(Delivery Start);

    [Page("Upload")]
    public record UploadModel(Upload Start);

    [Page("Islands")]
    public record IslandsModel(IReadOnlyList<Item> Items);

    /// <summary>What a user could have written.</summary>
    [Page("Texts")]
    public record TextsModel(string Text, string Html, IReadOnlyList<string> Addresses, string Nonce);

    [Page("Waiting")]
    public record WaitingModel(string Title);
}
