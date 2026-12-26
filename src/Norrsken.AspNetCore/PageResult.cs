using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
        var language = services.GetRequiredService<IOptions<NorrskenOptions>>().Value.Language;
        var name = HtmlEncoder.Default.Encode(_page.Name);
        string html, head, props;
        if (services.GetRequiredService<DotNetPages>().Find(Value.GetType()) is { } page)
        {
            html = page.Page.Render(Value, language);
            head = page.HeadTags;
            props = page.Page.Json(Value);
        }
        else
        {
            var renderer = services.GetService<IJavaScriptRenderer>() ?? throw new InvalidOperationException(
                $"'{_page.Name}' is a page in TypeScript. Add the package Norrsken.V8 and call AddNorrskenV8().");
            props = JsonSerializer.Serialize(Value, Value.GetType(), services.GetRequiredService<PageJson>().Options);
            try
            {
                (html, head) = await renderer.RenderAsync(_page.Name, props, language, httpContext.RequestAborted);
            }
            catch (PageRenderException e) when (e.ReloadTags is not null)
            {
                services.GetRequiredService<ILogger<PageResult>>().LogError("{Message}", e.Message);
                httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
                httpContext.Response.ContentType = "text/html; charset=utf-8";
                await httpContext.Response.WriteAsync(
                    $"<!doctype html><head><meta charset=\"utf-8\"><title>{name}</title>{e.ReloadTags}</head><pre>{HtmlEncoder.Default.Encode(e.Message)}</pre>",
                    httpContext.RequestAborted);
                return;
            }
        }

        // The page is a whole document. Norrsken adds what the browser needs to take over.
        var headStart = html.IndexOf("<head>", StringComparison.Ordinal) + "<head>".Length;
        var bodyEnd = html.LastIndexOf("</body>", StringComparison.Ordinal);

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
                $"<script id=\"norrsken-props\" type=\"application/json\" data-page=\"{name}\">",
                props,
                "</script>",
                html[bodyEnd..],
            ]),
            httpContext.RequestAborted);
    }
}

/// <summary>
/// The app's own JSON settings from <c>ConfigureHttpJsonOptions</c>, made safe to place inside HTML.
/// ASP.NET Core's default encoder leaves <c>&lt;</c> as it is, so a value could otherwise close the script tag.
/// </summary>
internal sealed class PageJson(IOptions<JsonOptions> options)
{
    public JsonSerializerOptions Options { get; } = new(options.Value.SerializerOptions)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };
}
