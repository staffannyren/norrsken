using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Norrsken;

/// <summary>
/// Asks Vite to render pages while <c>npm run dev</c> is running. Vite reads the source files, so a page changes when
/// it is saved. The plugin in @norrsken/core tells where the server is, and answers.
/// </summary>
internal sealed class ViteDevServer(IOptions<NorrskenOptions> options, IWebHostEnvironment environment) : IDisposable
{
    private readonly string _path = Path.Combine(environment.ContentRootPath, options.Value.BuildPath, "dev-server");
    private readonly HttpClient _client = new();

    /// <summary>Returns null when the dev server isn't running.</summary>
    public async Task<(string Html, string HeadTags)?> RenderAsync(
        string page, string propsJson, string language, CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment() || !File.Exists(_path))
        {
            return null;
        }

        HttpResponseMessage response;
        try
        {
            var address = await File.ReadAllTextAsync(_path, cancellationToken);
            response = await _client.PostAsJsonAsync(address, new { page, props = propsJson, language }, cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError } or FileNotFoundException)
        {
            // It has stopped, but maybe not in a way that let it remove the file.
            return null;
        }

        using (response)
        {
            var rendered = (await response.Content.ReadFromJsonAsync<Rendered>(cancellationToken))!;
            return rendered.Error is null
                ? (rendered.Html!, rendered.Head)
                : throw new PageRenderException(page, rendered.Error) { ReloadTags = rendered.Head };
        }
    }

    public void Dispose() => _client.Dispose();

    private sealed record Rendered(string? Html, string Head, string? Error);
}
