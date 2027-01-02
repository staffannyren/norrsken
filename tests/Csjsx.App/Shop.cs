using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pageside;

namespace CsjsxApp;

public enum Shelf { Top, Bottom }

public record Tag([property: StringLength(5, ErrorMessage = "A tag has at most 5 letters.")] string Name);

/// <param name="Secret">No page reads it, so it must never leave the server.</param>
public record Goods(int Id, string Name, decimal Price, DateOnly Since, Shelf Shelf, long Code, string Secret, IReadOnlyList<Tag> Tags);

public record Label(int Id, [Required(ErrorMessage = "It needs a name.")] string Name, IReadOnlyList<Tag> Tags);

/// <param name="Lines">How many of each.</param>
/// <param name="IsGift">A page from before this was added doesn't send it.</param>
public record Basket(string? Note, [MinLength(1, ErrorMessage = "The basket is empty.")] List<Line> Lines, bool IsGift = false) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext context) =>
        Lines.Sum(l => l.Count) > 10 ? [new("At most 10 in all.", [nameof(Lines)])] : [];
}

public record Line(int Id, [Range(1, 9, ErrorMessage = "Between 1 and 9.")] int Count);

/// <summary>A property of each type that a field can have.</summary>
public class Everything
{
    [StringLength(20, ErrorMessage = "At most 20 letters.")]
    public string Text { get; set; } = "";
    public string? Note { get; set; }
    public bool Yes { get; set; }
    public int Count { get; set; }
    public long? Code { get; set; }
    public double Size { get; set; }
    public float? Weight { get; set; }
    [Range(0.0, 100.0, ErrorMessage = "Between 0 and 100."), DeniedValues(13, ErrorMessage = "Not 13.")]
    public decimal? Price { get; set; }
    public DateOnly Day { get; set; }
    public TimeOnly? Clock { get; set; }
    public DateTime? When { get; set; }
    public Shelf Shelf { get; set; }
    public Shelf? Other { get; set; }
    public Guid? Id { get; set; }

    /// <summary>No field is for it.</summary>
    [Range(0, 5, ErrorMessage = "The hidden one is wrong.")]
    public int Hidden { get; set; }

    public static Everything Example { get; } = new()
    {
        Text = "a \"b\" <c>", Note = "\"x\" </textarea>\ny", Yes = true, Count = -7, Code = 9007199254740993, Size = 1.5e-7, Weight = 1.1f,
        Price = 12.50m, Day = new(2026, 12, 27), Clock = new(7, 5), When = new(2026, 12, 27, 23, 59, 58), Shelf = Shelf.Bottom,
        Other = null, Id = new("0f8fad5b-d9cb-469f-a165-70867728950e"), Hidden = 5,
    };

    public override string ToString() => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"{Text}|{Note ?? "null"}|{Yes}|{Count}|{Code}|{Size}|{Weight}|{Price}|{Day:yyyy-MM-dd}|{Clock:HH:mm:ss}|{When:yyyy-MM-dd HH:mm:ss}|{Shelf}|{Other}|{Id}|{Hidden}");
}

/// <summary>What is chosen with radio buttons.</summary>
public record Choices(
    Shelf Shelf,
    [Required(ErrorMessage = "Choose another.")] Shelf? Other,
    [Required(ErrorMessage = "Choose a name.")] string Name,
    [Required(ErrorMessage = "Yes or no?")] bool? IsGift,
    decimal? Share);

public record Address(string Street, [Required(ErrorMessage = "Enter a city.")] string City);

public record Parcel(
    int Id,
    [StringLength(10, ErrorMessage = "At most 10 letters.")] string Text,
    [Required(ErrorMessage = "Enter a count."), Range(1, 9, ErrorMessage = "Between 1 and 9.")] int? Count,
    Shelf Shelf,
    List<string> Notes);

public record Delivery(Address Address, [MinLength(1, ErrorMessage = "Add a parcel.")] IReadOnlyList<Parcel> Parcels);

public record Attachment(string Note, IFormFile? File);

public record Upload(
    string Text,
    [Required(ErrorMessage = "Choose a photo."), MaxFileSize(1_500, ErrorMessage = "{0} can be at most {1}."), FileTypes("image/*")] IFormFile? Photo,
    [MaxLength(2, ErrorMessage = "At most 2 files."), FileTypes(".txt", ".csv", ErrorMessage = "Only texts.")] IReadOnlyList<IFormFile> Files,
    List<Attachment> Attachments);

/// <summary>What the app has as long as it runs.</summary>
public class Stock
{
    public int Disposed;

    /// <summary>How many slow searches have begun, and how many searches were canceled.</summary>
    public int Slow, Canceled;

    public IReadOnlyList<Goods> Goods { get; } =
    [
        new(1, "Coffee & <tea>", 12.50m, new(2026, 12, 1), Shelf.Bottom, 9007199254740993, "hidden", [new("new")]),
        new(2, "Åäö", 0.10m, new(2025, 1, 2), Shelf.Top, 2, "hidden", []),
    ];
}

/// <summary>What another class has methods from, and the page Calls also can call itself.</summary>
[Server]
public class Reports
{
    public Task<string> Read(int id) => Task.FromResult($"{GetType().Name} {id}");

    public Task Send(Dictionary<string, List<Line>> lines) => Task.CompletedTask;
}

/// <summary>What it inherits is only for those who have logged in, just as its own method.</summary>
[Server, Authorize]
public class OwnReports(ClaimsPrincipal user) : Reports
{
    /// <summary>The same name as the one that it inherits.</summary>
    public Task<string> Read(string name) => Task.FromResult($"{name} for {user.Identity!.Name}");
}

/// <summary>What the page Calls can call.</summary>
[Server]
public class Shop(Stock stock, ClaimsPrincipal user, HttpContext context) : IAsyncDisposable
{
    public async Task<IReadOnlyList<Goods>> Find(string text, CancellationToken cancellation)
    {
        if (text == "slow")
        {
            Interlocked.Increment(ref stock.Slow);
        }

        try
        {
            await Task.Delay(text == "slow" ? 5000 : 1, cancellation);
        }
        catch (OperationCanceledException)
        {
            Interlocked.Increment(ref stock.Canceled);
            throw;
        }

        return [.. stock.Goods.Where(g => g.Name.Contains(text, StringComparison.OrdinalIgnoreCase))];
    }

    public ValueTask<Goods?> Get(int id) => ValueTask.FromResult(stock.Goods.FirstOrDefault(g => g.Id == id));

    /// <summary>The same as another, but with something else.</summary>
    public Task<string> Get(string name) => Task.FromResult($"{name} on {context.Request.Path}");

    public Task<decimal> Price(Basket basket) => Task.FromResult(basket.Lines.Sum(l => l.Count * stock.Goods.First(g => g.Id == l.Id).Price));

    public Task Rename(Label label) => label.Name == "taken" ? throw new ValidationException("The name is taken.") : Task.CompletedTask;

    public Task Check([Range(1, 5, ErrorMessage = "From 1 to 5.")] int number, string? comment) =>
        comment == "crash" ? throw new InvalidOperationException("A secret detail.") : Task.CompletedTask;

    public Task<string> Fill(Everything everything) => everything.Text switch
    {
        "taken" => throw new ValidationException(new ValidationResult("The text is taken.", [nameof(everything.Text)]), null, null),
        "crash" => throw new InvalidOperationException("A secret detail."),
        _ => Task.FromResult(everything.ToString()),
    };

    public Task<string> Choose(Choices choices) => Task.FromResult($"{choices with { Share = choices.Share * 100 }}");

    public Task<string> Deliver(Delivery delivery) => delivery.Parcels.Select(p => p.Text).ToList().IndexOf("taken") is >= 0 and var i
        ? throw new ValidationException(new ValidationResult("The text is taken.", [$"{nameof(delivery.Parcels)}[{i}].Text"]), null, null)
        : Task.FromResult(System.Text.Json.JsonSerializer.Serialize(delivery));

    public async Task<string> Store(Upload upload)
    {
        IFormFile?[] files = [upload.Photo, .. upload.Files, .. upload.Attachments.Select(a => a.File)];
        return $"{upload.Text}: {string.Join(", ", await Task.WhenAll(files.Select(Read)))} {string.Join(",", upload.Attachments.Select(a => a.Note))}";

        static async Task<string> Read(IFormFile? file)
        {
            if (file is null)
            {
                return "none";
            }

            using var reader = new StreamReader(file.OpenReadStream());
            return $"{file.FileName} ({await reader.ReadToEndAsync()})";
        }
    }

    [RequestSizeLimit(2_000)]
    public Task<long> Measure(IFormFile file, int times = 1) => Task.FromResult(file.Length * times);

    /// <summary>What a page doesn't send gets the value that is here.</summary>
    public Task<string> Pack(
        int id, int count = 2, decimal price = 1.5m, Shelf shelf = Shelf.Bottom, Shelf? other = Shelf.Bottom, Shelf? none = null,
        DateOnly day = default, [StringLength(5, ErrorMessage = "At most 5 letters.")] string note = "x", string? comment = null) =>
        Task.FromResult(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{id}|{count}|{price}|{shelf}|{other}|{none}|{day:yyyy-MM-dd}|{note}|{comment ?? "null"}"));

    [Authorize]
    public Task<string> Whoami() => Task.FromResult(user.Identity!.Name!);

    /// <summary>No page calls it, so nobody can.</summary>
    public Task<string> Unused() => Task.FromResult("unused");

    public ValueTask DisposeAsync()
    {
        Interlocked.Increment(ref stock.Disposed);
        return ValueTask.CompletedTask;
    }
}
