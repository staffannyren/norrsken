using Microsoft.Extensions.DependencyInjection;

namespace Norrsken;

/// <summary>Adds V8 to an app that uses Norrsken.</summary>
public static class V8Extensions
{
    /// <summary>
    /// Renders pages in React and SolidJS on the server. Pages in C# don't need it. During development it also writes
    /// the types of the view models to <c>Pages/models.ts</c>, and uses Vite's dev server when that is running.
    /// </summary>
    public static IServiceCollection AddNorrskenV8(this IServiceCollection services, Action<V8Options>? configure = null)
    {
        var options = services.AddOptions<V8Options>()
            .Validate(o => o.MaxRenderers > 0, "V8Options.MaxRenderers must be at least 1.")
            .Validate(o => o.RenderTimeout > TimeSpan.Zero, "V8Options.RenderTimeout must be positive.")
            .ValidateOnStart();
        if (configure is not null)
        {
            options.Configure(configure);
        }

        services.AddSingleton<ViteBuild>();
        services.AddSingleton<ViteDevServer>();
        services.AddHostedService<ModelTypes>();
        services.AddSingleton<V8PageRenderer>();
        return services.AddSingleton<IJavaScriptRenderer, JavaScriptRenderer>();
    }
}
