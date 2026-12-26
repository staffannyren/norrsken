using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Orders;

namespace Norrsken.Tests;

/// <summary>Tests whole requests against the sample app. Its client must be built first.</summary>
public sealed partial class PageTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>, IAsyncDisposable
{
    private WebApplication? _app;

    private static readonly OrderRow Order = new(1, "Test", 10, OrderStatus.New, new(2026, 12, 1), null);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sends_a_document_rendered_by_React()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/orders", Cancellation);
        var html = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        Assert.StartsWith("<!doctype html><html lang=\"sv\"><head><meta charset=\"utf-8\">", html);
        Assert.Matches("<title>Ordrar</title>.*</head>", html);
        Assert.Contains("<th scope=\"row\">Åkessons Bageri</th><td>1 december 2026</td><td>Skickad</td>", html);
    }

    [Fact]
    public async Task Sends_the_view_model_with_the_apps_own_JSON_settings()
    {
        using var client = factory.CreateClient();

        var props = Props(await client.GetStringAsync("/orders", Cancellation));

        var order = props.GetProperty("orders")[0];
        Assert.Equal("shipped", order.GetProperty("status").GetString());
        Assert.Equal("2026-12-01", order.GetProperty("placed").GetString());
        Assert.Equal(1250.50m, order.GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task Serves_every_file_that_the_document_links_to()
    {
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/orders", Cancellation);

        var urls = AssetUrls().Matches(html).Select(m => m.Groups[1].Value).ToList();

        Assert.Contains(urls, u => u.EndsWith(".css"));
        Assert.Contains(urls, u => u.EndsWith(".js"));
        foreach (var url in urls)
        {
            var response = await client.GetAsync(url, Cancellation);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.MaxAge > TimeSpan.FromDays(300));
        }
    }

    [Fact]
    public async Task A_value_can_not_break_out_of_the_document()
    {
        const string attack = "</script><script>alert(1)</script>";
        using var client = CreateClient(app => app.MapPage("/test", () => new OrdersIndex([Order with { Customer = attack }])));

        var html = await client.GetStringAsync("/test", Cancellation);

        Assert.DoesNotContain("<script>alert", html);
        Assert.Equal(attack, Props(html).GetProperty("orders")[0].GetProperty("customer").GetString());
    }

    [Fact]
    public async Task A_page_endpoint_can_return_another_result()
    {
        using var client = CreateClient(app => app.MapPage("/test", () => Results.NotFound()));

        var response = await client.GetAsync("/test", Cancellation);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_page_can_have_another_status_code()
    {
        using var client = CreateClient(app => app.MapPage(
            "/test", () => Results.Extensions.Page(new OrdersIndex([Order]), StatusCodes.Status410Gone)));

        var response = await client.GetAsync("/test", Cancellation);

        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        Assert.Contains("<h1>Ordrar</h1>", await response.Content.ReadAsStringAsync(Cancellation));
    }

    [Fact]
    public async Task A_view_model_without_a_page_gives_an_error_that_says_what_to_do()
    {
        using var client = CreateClient(app => app.MapPage("/test", () => Order));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync("/test", Cancellation));

        Assert.Contains("Add [Page(", error.Message);
    }

    [Page("Orders/Missing")]
    private sealed record MissingPage;

    [Fact]
    public async Task A_page_without_a_TSX_file_gives_an_error_that_names_the_file()
    {
        using var client = CreateClient(app => app.MapPage("/test", () => new MissingPage()));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync("/test", Cancellation));

        Assert.Contains("Pages/Orders/Missing.tsx", error.Message);
    }

    [Fact]
    public async Task A_React_page_without_V8_gives_an_error_that_says_what_to_add()
    {
        using var client = CreateClient(app => app.MapPage("/test", () => new OrdersIndex([Order])), addV8: false);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync("/test", Cancellation));

        Assert.Contains("AddNorrskenV8()", error.Message);
    }

    /// <summary>A client for an app of its own that uses the sample's client build.</summary>
    private HttpClient CreateClient(Action<WebApplication> map, bool addV8 = true)
    {
        var sample = factory.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = sample });
        builder.WebHost.UseTestServer();
        builder.Services.AddNorrsken();
        if (addV8)
        {
            builder.Services.AddNorrskenV8();
        }

        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
        _app = builder.Build();
        map(_app);
        _app.Start();
        return _app.GetTestClient();
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    private static JsonElement Props(string html) =>
        JsonDocument.Parse(PropsScript().Match(html).Groups[1].Value).RootElement;

    [GeneratedRegex("""<script id="norrsken-props"[^>]*>(.*?)</script>""")]
    private static partial Regex PropsScript();

    [GeneratedRegex("""(?:href|src)="(/norrsken/[^"]+)""")]
    private static partial Regex AssetUrls();
}
