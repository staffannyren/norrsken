using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;

namespace Norrsken;

/// <summary>Adds Norrsken to an ASP.NET Core app.</summary>
public static class NorrskenExtensions
{
    /// <summary>Adds the services that render React pages.</summary>
    public static IServiceCollection AddNorrsken(this IServiceCollection services, Action<NorrskenOptions>? configure = null)
    {
        var options = services.AddOptions<NorrskenOptions>()
            .Validate(o => o.MaxRenderers > 0, "NorrskenOptions.MaxRenderers must be at least 1.")
            .Validate(o => o.RenderTimeout > TimeSpan.Zero, "NorrskenOptions.RenderTimeout must be positive.")
            .ValidateOnStart();
        if (configure is not null)
        {
            options.Configure(configure);
        }

        services.AddSingleton<PageJson>();
        services.AddSingleton<ClientAssets>();
        services.AddSingleton<PageRenderer>();
        services.AddSingleton<DotNetPages>();
        return services;
    }

    /// <summary>Serves the JavaScript and CSS that Vite has built.</summary>
    public static IApplicationBuilder UseNorrsken(this IApplicationBuilder app)
    {
        var directory = app.ApplicationServices.GetRequiredService<ClientAssets>().Directory;
        if (!Directory.Exists(directory))
        {
            throw new InvalidOperationException(
                $"There is no client build in '{directory}'. Run 'npm install' and 'npm run build' first.");
        }

        return app.UseStaticFiles(new StaticFileOptions
        {
            RequestPath = ClientAssets.RequestPath,
            FileProvider = new PhysicalFileProvider(directory),
            // File names contain a hash of the content, so a file never changes.
            OnPrepareResponse = context =>
                context.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable",
        });
    }

    /// <summary>
    /// Maps a GET endpoint whose view model is shown as a React page. The view model needs a <see cref="PageAttribute"/>.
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
    /// Shows a view model as a React page. Use it when an endpoint returns different kinds of results,
    /// or a page with another status code than 200.
    /// </summary>
    public static IResult Page(this IResultExtensions results, object model, int? statusCode = null) =>
        new PageResult(model, statusCode);
}
