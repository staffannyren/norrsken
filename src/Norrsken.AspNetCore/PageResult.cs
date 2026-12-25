using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Norrsken;

/// <summary>
/// Renders a view model with the page that its <see cref="PageAttribute"/> names.
/// </summary>
public sealed class PageResult : IResult, IStatusCodeHttpResult, IValueHttpResult
{
    private readonly PageAttribute _page;

    internal PageResult(object model, int? statusCode = null)
    {
        _page = model.GetType().GetCustomAttribute<PageAttribute>()
            ?? throw new InvalidOperationException(
                $"'{model.GetType()}' can't be shown as a page. Add [Page(\"...\")] with the name of its file.");
        Value = model;
        StatusCode = statusCode;
    }

    /// <summary>The view model.</summary>
    public object Value { get; }

    /// <inheritdoc />
    public int? StatusCode { get; }

    /// <inheritdoc />
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        var services = httpContext.RequestServices;
        var options = services.GetRequiredService<IOptions<NorrskenOptions>>().Value;
        var head = services.GetRequiredService<ClientAssets>().HeadTags(_page.Name);
        var dotNetPage = services.GetRequiredService<DotNetPages>().Find(Value.GetType());
        var json = services.GetRequiredService<PageJson>();
        var props = JsonSerializer.Serialize(Value, Value.GetType(), dotNetPage is null ? json.Options : json.OptionsFor(dotNetPage));
        var html = dotNetPage is not null
            ? dotNetPage.Render(Value, options.Language)
            : await (services.GetService<IJavaScriptRenderer>() ?? throw new InvalidOperationException(
                    $"'{_page.Name}' is a page in TypeScript. Add the package Norrsken.V8 and call AddNorrskenV8()."))
                .RenderAsync(_page.Name, props, options.Language, httpContext.RequestAborted);

        // The page is a whole document. Norrsken adds what the browser needs to take over.
        var headStart = html.IndexOf("<head>", StringComparison.Ordinal) + "<head>".Length;
        var bodyEnd = html.LastIndexOf("</body>", StringComparison.Ordinal);
        var page = HtmlEncoder.Default.Encode(_page.Name);

        if (StatusCode is { } statusCode)
        {
            httpContext.Response.StatusCode = statusCode;
        }

        httpContext.Response.ContentType = "text/html; charset=utf-8";
        await httpContext.Response.WriteAsync(string.Concat(
            [
                "<!doctype html>",
                html[..headStart],
                "<meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">",
                head,
                html[headStart..bodyEnd],
                $"<script id=\"norrsken-props\" type=\"application/json\" data-page=\"{page}\">",
                props,
                "</script>",
                html[bodyEnd..],
            ]),
            httpContext.RequestAborted);
    }
}

/// <summary>
/// JSON settings made safe to place inside HTML: the app's own from <c>ConfigureHttpJsonOptions</c>, or for a page in C#
/// those of its <c>JsonSerializerContext</c>, since that is what reads the JSON in the browser.
/// ASP.NET Core's default encoder leaves <c>&lt;</c> as it is, so a value could otherwise close the script tag.
/// </summary>
internal sealed class PageJson(IOptions<JsonOptions> options)
{
    private readonly ConcurrentDictionary<IDotNetPage, JsonSerializerOptions> _pages = new();

    public JsonSerializerOptions Options { get; } = Safe(options.Value.SerializerOptions);

    public JsonSerializerOptions OptionsFor(IDotNetPage page) => _pages.GetOrAdd(page, static page => Safe(page.Json.Options));

    private static JsonSerializerOptions Safe(JsonSerializerOptions options) =>
        new(options) { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };
}
