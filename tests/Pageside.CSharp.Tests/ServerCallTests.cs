using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CsjsxApp;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Pageside.CSharp.Tests;

/// <summary>Tests the endpoints for classes marked [Server], with what anyone could send to them.</summary>
public sealed class ServerCallTests(WebApplicationFactory<Program> app) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task A_method_gets_its_arguments_and_only_what_the_page_reads_is_sent()
    {
        var response = await Call("Shop.Get", """{ "id": 1 }""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json; charset=utf-8", response.Content.Headers.ContentType!.ToString());
        Assert.True(response.Headers.CacheControl!.NoStore);
        var goods = JsonDocument.Parse(await Text(response)).RootElement;
        Assert.Equal("Coffee & <tea>", goods.GetProperty("Name").GetString());
        Assert.Equal("12.50", goods.GetProperty("Price").GetString());
        Assert.Equal("9007199254740993", goods.GetProperty("Code").GetString());
        Assert.False(goods.TryGetProperty("Secret", out _));

        Assert.Equal("null", await Text(await Call("Shop.Get", """{ "id": 3 }""")));
        Assert.Equal("\"x on /pageside/Calls/Shop.Get-2\"", await Text(await Call("Shop.Get-2", """{ "name": "x" }""")));
        var nothing = await Call("Shop.Check", """{ "number": 5, "comment": null }""");
        Assert.Equal((HttpStatusCode.NoContent, ""), (nothing.StatusCode, await Text(nothing)));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "Sec-Fetch-Site", "same-origin")]
    [InlineData(HttpStatusCode.Forbidden, "Sec-Fetch-Site", "cross-site")]
    [InlineData(HttpStatusCode.Forbidden, "Sec-Fetch-Site", "same-site")]
    [InlineData(HttpStatusCode.Forbidden, "Sec-Fetch-Site", "none")]
    [InlineData(HttpStatusCode.OK, "Origin", "http://localhost")]
    [InlineData(HttpStatusCode.OK, "Origin", "https://localhost")]
    [InlineData(HttpStatusCode.Forbidden, "Origin", "http://localhost:81")]
    [InlineData(HttpStatusCode.Forbidden, "Origin", "https://evil.test")]
    [InlineData(HttpStatusCode.Forbidden, "Origin", "null")]
    public async Task Other_sites_can_not_call(HttpStatusCode expected, string header, string value)
    {
        var response = await Call("Shop.Get", """{ "id": 1 }""", request => request.Headers.Add(header, value));

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("Shop.Get", "")]
    [InlineData("Shop.Get", "{")]
    [InlineData("Shop.Get", "[1]")]
    [InlineData("Shop.Get", "{}")]
    [InlineData("Shop.Get", """{ "id": null }""")]
    [InlineData("Shop.Get", """{ "id": "x" }""")]
    [InlineData("Shop.Get", """{ "id": 3000000000 }""")]
    [InlineData("Shop.Get-2", """{ "name": null }""")]
    [InlineData("Shop.Price", """{ "basket": null }""")]
    [InlineData("Shop.Price", """{ "basket": { "note": null } }""")]
    [InlineData("Shop.Price", """{ "basket": { "note": null, "lines": null } }""")]
    public async Task What_the_method_does_not_take_is_refused(string method, string body)
    {
        var response = await Call(method, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("The arguments are missing or can't be read.", await Text(response));
    }

    [Fact]
    public async Task A_page_from_before_a_parameter_was_added_can_still_call()
    {
        Assert.Equal("\"1|2|1.5|Bottom|Bottom||0001-01-01|x|null\"", await Text(await Call("Shop.Pack", """{ "id": 1 }""")));
        Assert.Equal("\"1|2|1.5|Top|||0001-01-01|x|y\"", await Text(await Call("Shop.Pack", """{ "id": 1, "shelf": 0, "other": null, "comment": "y" }""")));
        Assert.Equal("\"25.00\"", await Text(await Call("Shop.Price", """{ "basket": { "note": null, "lines": [{ "id": 1, "count": 2 }] } }""")));
        Assert.Equal(HttpStatusCode.BadRequest, (await Call("Shop.Pack", """{ "count": 1 }""")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call("Shop.Pack", """{ "id": 1, "note": null }""")).StatusCode);
    }

    [Theory]
    [InlineData("Shop.Check", """{ "number": 6, "comment": null }""", "number", "From 1 to 5.")]
    [InlineData("Shop.Rename", """{ "label": { "id": 1, "name": " ", "tags": [] } }""", "label.Name", "It needs a name.")]
    [InlineData("Shop.Rename", """{ "label": { "id": 1, "name": "x", "tags": [{ "name": "short" }, { "name": "longer" }] } }""", "label.Tags[1].Name", "A tag has at most 5 letters.")]
    [InlineData("Shop.Rename", """{ "label": { "id": 1, "name": "taken", "tags": [] } }""", "", "The name is taken.")]
    [InlineData("Shop.Price", """{ "basket": { "note": null, "lines": [] } }""", "basket.Lines", "The basket is empty.")]
    [InlineData("Shop.Price", """{ "basket": { "note": null, "lines": [{ "id": 1, "count": 9 }, { "id": 2, "count": 0 }] } }""", "basket.Lines[1].Count", "Between 1 and 9.")]
    [InlineData("Shop.Price", """{ "basket": { "note": null, "lines": [{ "id": 1, "count": 9 }, { "id": 2, "count": 9 }] } }""", "basket.Lines", "At most 10 in all.")]
    public async Task What_is_not_valid_is_refused(string method, string body, string where, string message)
    {
        var response = await Call(method, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = JsonDocument.Parse(await Text(response)).RootElement.GetProperty("errors");
        Assert.Equal((where, message), (Assert.Single(errors.EnumerateObject()).Name, Assert.Single(errors.GetProperty(where).EnumerateArray()).GetString()));
    }

    [Fact]
    public async Task Only_JSON_to_what_a_page_calls_is_answered()
    {
        var form = await Call("Shop.Get", "id=1", request => request.Content!.Headers.ContentType = new("application/x-www-form-urlencoded"));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, form.StatusCode);
        var text = await Call("Shop.Get", """{ "id": 1 }""", request => request.Content!.Headers.ContentType = new("text/plain"));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, text.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await app.CreateClient().GetAsync("/pageside/Calls/Shop.Get", Cancellation)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Call("Shop.Unused", "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Call("Shop.DisposeAsync", "{}")).StatusCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "X-Requested-With", "XMLHttpRequest")]
    // A form on another site can send the same, but no header of its own. An old browser doesn't tell where it comes from either.
    [InlineData(HttpStatusCode.Forbidden, "X-Other", "")]
    [InlineData(HttpStatusCode.Forbidden, "X-Requested-With", "XMLHttpRequest", "Sec-Fetch-Site", "cross-site")]
    [InlineData(HttpStatusCode.Forbidden, "X-Requested-With", "XMLHttpRequest", "Origin", "https://evil.test")]
    public async Task Other_sites_can_not_send_files(HttpStatusCode expected, params string[] headers)
    {
        var response = await Send("Upload/Shop.Measure", """{ "file": 0, "times": 3 }""", headers, "abcd");

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(expected == HttpStatusCode.OK ? "\"12\"" : "", await Text(response));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "Upload/Shop.Measure", """{ "file": 0 }""")]
    [InlineData(HttpStatusCode.BadRequest, "Upload/Shop.Measure", """{ "file": 1 }""")]
    [InlineData(HttpStatusCode.BadRequest, "Upload/Shop.Measure", """{ "file": "0" }""")]
    [InlineData(HttpStatusCode.BadRequest, "Upload/Shop.Measure", """{ "file": {} }""")]
    [InlineData(HttpStatusCode.BadRequest, "Upload/Shop.Measure", """{ "file": null }""")]
    [InlineData(HttpStatusCode.BadRequest, "Upload/Shop.Measure", "")]
    // It doesn't take files, so there is no reason to read a form.
    [InlineData(HttpStatusCode.UnsupportedMediaType, "Shop.Get", """{ "id": 1 }""")]
    public async Task Only_a_file_that_is_there_is_taken(HttpStatusCode expected, string method, string arguments)
    {
        Assert.Equal(expected, (await Send(method, arguments, ["X-Requested-With", "x"], "abcd")).StatusCode);
    }

    [Theory]
    [InlineData("multipart/form-data", "x")]
    [InlineData("multipart/form-data; boundary=b", "x")]
    [InlineData("multipart/form-data; boundary=b", "--b\r\nContent-Disposition: form-data; name=\"arguments\"\r\n\r\n{ \"file\"")]
    public async Task A_form_that_can_not_be_read_is_refused(string type, string body)
    {
        var response = await Call("Upload/Shop.Measure", body, request =>
        {
            request.Headers.Add("X-Requested-With", "x");
            request.Content!.Headers.ContentType = MediaTypeHeaderValue.Parse(type);
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("a.png", "image/png", "ok", null)]
    [InlineData("a.png", "IMAGE/PNG; x=y", "ok", null)]
    [InlineData("a.png", "text/plain", "ok", "Photo must be one of these types: image/*.")]
    [InlineData("a.png", null, "ok", "Photo must be one of these types: image/*.")]
    [InlineData("a.png", "imagery/png", "ok", "Photo must be one of these types: image/*.")]
    public async Task The_rules_for_a_file_are_checked(string name, string? type, string text, string? error)
    {
        using var content = new MultipartFormDataContent { { new StringContent("""{ "upload": { "text": "", "photo": 0, "files": [], "attachments": [] } }"""), "arguments" } };
        var file = new StringContent(text);
        file.Headers.ContentType = type is null ? null : MediaTypeHeaderValue.Parse(type);
        content.Add(file, "0", name);
        var response = await Call("Upload/Shop.Store", "", request => (request.Content, _) = (content, request.Headers.TryAddWithoutValidation("X-Requested-With", "x")));

        Assert.Equal(error is null ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(error ?? "a.png (ok)", await Text(response));
    }

    [Fact]
    public async Task A_method_can_be_for_those_who_have_logged_in()
    {
        var client = app.CreateClient(new() { AllowAutoRedirect = false });
        // The page asks like this, so that it isn't sent to a page where the user can log in.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Call("Shop.Whoami", "{}", r => r.Headers.Add("X-Requested-With", "XMLHttpRequest"), client)).StatusCode);

        await client.GetAsync("/log-in", Cancellation);

        Assert.Equal("\"Åsa\"", await Text(await Call("Shop.Whoami", "{}", client: client)));
    }

    [Fact]
    public async Task What_is_on_a_class_protects_what_it_inherits()
    {
        var client = app.CreateClient(new() { AllowAutoRedirect = false });
        Assert.Equal("\"Reports 1\"", await Text(await Call("Reports.Read", """{ "id": 1 }""", client: client)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Call("OwnReports.Read", """{ "name": "x" }""", AsPage, client)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Call("OwnReports.Read-2", """{ "id": 1 }""", AsPage, client)).StatusCode);

        await client.GetAsync("/log-in", Cancellation);

        Assert.Equal("\"x for Åsa\"", await Text(await Call("OwnReports.Read", """{ "name": "x" }""", client: client)));
        // It is the class that the page uses that is made.
        Assert.Equal("\"OwnReports 1\"", await Text(await Call("OwnReports.Read-2", """{ "id": 1 }""", client: client)));

        static void AsPage(HttpRequestMessage request) => request.Headers.Add("X-Requested-With", "XMLHttpRequest");
    }

    [Fact]
    public async Task The_errors_stop_when_there_are_many()
    {
        var lines = string.Join(",", Enumerable.Repeat("""{ "id": 1, "count": 0 }""", 10_000));
        var errors = await Errors("Shop.Price", $$"""{ "basket": { "note": null, "lines": [{{lines}}] } }""");
        Assert.Equal(200, errors.Count);
        Assert.Equal("basket.Lines[199].Count", errors[^1]);

        // The key is in every path.
        errors = await Errors("Reports.Send", $$"""{ "lines": { "ok": [], "{{new string('x', 1_000_000)}}": [{{lines}}] } }""");
        Assert.Equal(200, errors.Count);
        Assert.Equal($"lines[{new string('x', 100)}…][199].Count", errors[^1]);

        async Task<List<string>> Errors(string method, string body)
        {
            var response = await Call(method, body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            return [.. JsonDocument.Parse(await Text(response)).RootElement.GetProperty("errors").EnumerateObject().Select(e => e.Name)];
        }
    }

    [Fact]
    public async Task The_class_is_cleaned_up_also_when_a_method_throws()
    {
        var stock = app.Services.GetRequiredService<Stock>();
        var before = stock.Disposed;

        var response = await Call("Shop.Check", """{ "number": 1, "comment": "crash" }""");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(before + 1, stock.Disposed);
        await Call("Shop.Check", """{ "number": 1, "comment": null }""");
        Assert.Equal(before + 2, stock.Disposed);
    }

    [Fact]
    public async Task The_endpoints_have_what_is_on_the_methods_and_what_the_app_adds()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = typeof(Program).Assembly.GetName().Name });
        builder.WebHost.UseSetting(WebHostDefaults.ServerUrlsKey, "http://127.0.0.1:0");
        builder.Services.AddPageside();
        await using var other = builder.Build();
        other.MapPage("/calls", () => new CallsModel("Calls"));

        // A page that calls the server can't work without this.
        await other.StartAsync(Cancellation);
        using var client = new HttpClient { BaseAddress = new(other.Urls.Single()) };
        Assert.Equal(HttpStatusCode.InternalServerError, (await client.GetAsync("/calls", Cancellation)).StatusCode);

        other.MapServerCalls().WithMetadata("all");
        var endpoints = ((IEndpointRouteBuilder)other).DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/pageside/")).ToDictionary(e => e.RoutePattern.RawText!);
        Assert.Contains("all", endpoints["/pageside/Calls/Shop.Get"].Metadata.OfType<string>());
        Assert.Null(endpoints["/pageside/Calls/Shop.Get"].Metadata.GetMetadata<IAuthorizeData>());
        Assert.NotNull(endpoints["/pageside/Calls/Shop.Whoami"].Metadata.GetMetadata<IAuthorizeData>());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/calls", Cancellation)).StatusCode);
    }

    [Fact]
    public async Task A_method_can_say_how_large_a_request_can_be()
    {
        // ASP.NET Core follows the attribute itself, but not in the server that the other tests use.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = typeof(Program).Assembly.GetName().Name });
        builder.WebHost.UseSetting(WebHostDefaults.ServerUrlsKey, "http://127.0.0.1:0");
        builder.Services.AddPageside();
        builder.Services.AddSingleton<Stock>();
        await using var other = builder.Build();
        other.MapServerCalls();
        await other.StartAsync(Cancellation);
        using var client = new HttpClient { BaseAddress = new(other.Urls.Single()) };

        Assert.Equal(HttpStatusCode.OK, (await Measure("abcd")).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Measure(new('x', 2_000))).StatusCode);

        Task<HttpResponseMessage> Measure(string file) => Send("Upload/Shop.Measure", """{ "file": 0 }""", ["X-Requested-With", "x"], file, client);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("all", false)]
    [InlineData("group", false)]
    [InlineData("fallback", false)]
    [InlineData("production", false)]
    public async Task The_log_says_which_methods_anyone_can_call(string protection, bool isTold)
    {
        var log = new Logged();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(Program).Assembly.GetName().Name,
            EnvironmentName = protection == "production" ? "Production" : "Development",
        });
        builder.WebHost.UseSetting(WebHostDefaults.ServerUrlsKey, "http://127.0.0.1:0");
        builder.Logging.ClearProviders().AddProvider(log);
        builder.Services.AddPageside();
        builder.Services.AddAuthorization(options => options.FallbackPolicy = protection == "fallback" ? options.DefaultPolicy : null);
        await using var other = builder.Build();
        var calls = protection == "group" ? other.MapGroup("").RequireAuthorization().MapServerCalls() : other.MapServerCalls();
        if (protection == "all")
        {
            calls.RequireAuthorization();
        }

        await other.StartAsync(Cancellation);

        var told = log.Messages.Where(m => m.Contains("Anyone can call")).ToList();
        Assert.Equal(isTold ? 1 : 0, told.Count);
        if (isTold)
        {
            Assert.Contains(" Shop.Get,", told[0]);
            Assert.Contains(" Reports.Read,", told[0]);
            Assert.DoesNotContain("Shop.Whoami", told[0]);
            Assert.DoesNotContain("OwnReports", told[0]);
        }
    }

    private sealed class Logged : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Enqueue(formatter(state, exception));

        public void Dispose()
        {
        }
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private async Task<HttpResponseMessage> Call(string method, string body, Action<HttpRequestMessage>? change = null, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/pageside/{(method.Contains('/') ? method : $"Calls/{method}")}")
        {
            Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };
        change?.Invoke(request);
        return await (client ?? app.CreateClient()).SendAsync(request, Cancellation);
    }

    /// <summary>Sends a file with the number 0, as the page does.</summary>
    private Task<HttpResponseMessage> Send(string method, string arguments, string[] headers, string file, HttpClient? client = null) => Call(method, "", request =>
    {
        request.Content = new MultipartFormDataContent { { new StringContent(arguments), "arguments" }, { new StringContent(file), "0", "a.txt" } };
        foreach (var header in headers.Chunk(2))
        {
            request.Headers.Add(header[0], header[1]);
        }
    }, client);

    private static Task<string> Text(HttpResponseMessage response) => response.Content.ReadAsStringAsync(Cancellation);
}
