using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Norrsken;

/// <summary>Adds Norrsken to an ASP.NET Core app.</summary>
public static class NorrskenExtensions
{
    internal const string RequestPath = "/norrsken";

    /// <summary>File names have a hash of the content, so a file never changes.</summary>
    private const string Forever = "public, max-age=31536000, immutable";

    /// <summary>Adds the services that show pages. Pages in React and SolidJS also need the package Norrsken.V8.</summary>
    public static IServiceCollection AddNorrsken(this IServiceCollection services, Action<NorrskenOptions>? configure = null)
    {
        var options = services.AddOptions<NorrskenOptions>();
        if (configure is not null)
        {
            options.Configure(configure);
        }

        services.AddSingleton<PageJson>();
        services.AddSingleton<DotNetPages>();
        return services;
    }

    /// <summary>Serves the JavaScript and CSS of the pages.</summary>
    public static IApplicationBuilder UseNorrsken(this IApplicationBuilder app)
    {
        var pages = app.ApplicationServices.GetRequiredService<DotNetPages>();
        app.Use((context, next) =>
            context.Request.Path.StartsWithSegments(RequestPath, out var rest) && pages.FindFile(rest.Value!.TrimStart('/')) is { } file
                ? WriteAsync(context, file)
                : next(context));

        var environment = app.ApplicationServices.GetRequiredService<IWebHostEnvironment>();
        var directory = Path.Combine(
            environment.ContentRootPath, app.ApplicationServices.GetRequiredService<IOptions<NorrskenOptions>>().Value.BuildPath, "client");
        if (Directory.Exists(directory))
        {
            return app.UseStaticFiles(new StaticFileOptions
            {
                RequestPath = RequestPath,
                FileProvider = new PhysicalFileProvider(directory),
                OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = Forever,
            });
        }

        // During development, Vite can be there instead of a build.
        return pages.Any || environment.IsDevelopment() ? app : throw new InvalidOperationException(
            $"There is no client build in '{directory}'. Run 'npm install' and 'npm run build' first.");
    }

    private static Task WriteAsync(HttpContext context, PageAsset file)
    {
        context.Response.ContentType = file.IsStyle ? "text/css; charset=utf-8" : "text/javascript; charset=utf-8";
        context.Response.ContentLength = file.Content.Length;
        context.Response.Headers.CacheControl = Forever;
        return HttpMethods.IsHead(context.Request.Method) ? Task.CompletedTask : context.Response.Body.WriteAsync(file.Content).AsTask();
    }

    /// <summary>
    /// Maps a GET endpoint whose view model is shown as a page. The view model needs a <see cref="PageAttribute"/>.
    /// The handler can also return an <see cref="IResult"/>, such as <c>Results.NotFound()</c>.
    /// </summary>
    public static RouteHandlerBuilder MapPage(
        this IEndpointRouteBuilder endpoints, [StringSyntax("Route")] string pattern, Delegate handler) =>
        endpoints.MapGet(pattern, handler)
            .ExcludeFromDescription()
            .AddEndpointFilter(async (context, next) => await next(context) switch
            {
                IResult result => result,
                null => throw new InvalidOperationException(
                    $"The page '{pattern}' returned null. Return Results.NotFound() when there is nothing to show."),
                var model => new PageResult(model),
            });

    /// <summary>
    /// Shows a view model as a page. Use it when an endpoint returns different kinds of results,
    /// or a page with another status code than 200.
    /// </summary>
    public static IResult Page(this IResultExtensions results, object model, int? statusCode = null) =>
        new PageResult(model, statusCode);
}
