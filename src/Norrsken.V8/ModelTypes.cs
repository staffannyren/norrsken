using System.Reflection;
using System.Reflection.Metadata;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

[assembly: MetadataUpdateHandler(typeof(Norrsken.ModelTypes))]

namespace Norrsken;

/// <summary>
/// Keeps <c>Pages/models.ts</c> up to date with the view models during development, so that the pages can import their types.
/// </summary>
internal sealed class ModelTypes(IWebHostEnvironment environment, DotNetPages dotNetPages, IOptions<JsonOptions> json, ILogger<ModelTypes> logger)
    : IHostedService
{
    private static event Action? Changed;

    /// <summary>Runs when <c>dotnet watch</c> has changed the running app.</summary>
    internal static void UpdateApplication(Type[]? _) => Changed?.Invoke();

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (environment.IsDevelopment() && File.Exists(Path.Combine(environment.ContentRootPath, "package.json")))
        {
            Write();
            Changed += Write;
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Changed -= Write;
        return Task.CompletedTask;
    }

    private void Write()
    {
        var path = Path.Combine(environment.ContentRootPath, "Pages", "models.ts");
        try
        {
            var models = AppAssemblies.Of(environment)
                .SelectMany(a => a.GetTypes())
                .Where(t => t.IsDefined(typeof(PageAttribute)) && dotNetPages.Find(t) is null)
                .OrderBy(t => t.GetCustomAttribute<PageAttribute>()!.Name, StringComparer.Ordinal);
            var types = TypeScript.Module(models, json.Value.SerializerOptions);
            if (!File.Exists(path) || File.ReadAllText(path).ReplaceLineEndings("\n") != types)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, types);
            }
        }
        catch (Exception e)
        {
            // The app works without the types, so this must not stop it.
            logger.LogWarning(e, "The types of the view models could not be written to '{Path}'.", path);
        }
    }
}
