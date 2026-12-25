using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace Norrsken;

/// <summary>
/// Knows which JavaScript and CSS files a page needs, from the manifest that Vite writes.
/// </summary>
internal sealed class ViteBuild(IOptions<NorrskenOptions> options, IWebHostEnvironment environment)
{
    private readonly Lazy<Dictionary<string, Chunk>> _manifest = new(() =>
    {
        var path = Path.Combine(environment.ContentRootPath, options.Value.BuildPath, "client", ".vite", "manifest.json");
        return File.Exists(path)
            ? JsonSerializer.Deserialize<Dictionary<string, Chunk>>(File.ReadAllText(path), JsonSerializerOptions.Web)!
            : throw new InvalidOperationException(
                $"There is no client build in '{Path.GetDirectoryName(Path.GetDirectoryName(path))}'. Run 'npm run dev' while you develop, or 'npm run build'.");
    });

    /// <summary>The tags that belong in the document's head for the given page.</summary>
    public string HeadTags(string page)
    {
        var chunks = new List<Chunk>();
        Collect(_manifest.Value.First(c => c.Value.IsEntry).Key, chunks);
        Collect($"Pages/{page}.tsx", chunks);

        var html = new StringBuilder();
        foreach (var css in chunks.SelectMany(c => c.Css ?? []).Distinct())
        {
            html.Append($"<link rel=\"stylesheet\" href=\"{Url(css)}\">");
        }

        // The page and shared chunks are loaded by the entry. Preloading them saves a round trip.
        foreach (var chunk in chunks.Skip(1))
        {
            html.Append($"<link rel=\"modulepreload\" href=\"{Url(chunk.File)}\">");
        }

        return html.Append($"<script type=\"module\" src=\"{Url(chunks[0].File)}\"></script>").ToString();
    }

    private void Collect(string key, List<Chunk> chunks)
    {
        if (!_manifest.Value.TryGetValue(key, out var chunk))
        {
            throw new InvalidOperationException(
                $"'{key}' is not in the client build. Check that the file exists, and run the client build again.");
        }

        if (chunks.Contains(chunk))
        {
            return;
        }

        chunks.Add(chunk);
        foreach (var import in chunk.Imports ?? [])
        {
            Collect(import, chunks);
        }
    }

    private static string Url(string file) => HtmlEncoder.Default.Encode($"/norrsken/{file}");

    private sealed class Chunk
    {
        public required string File { get; init; }
        public bool IsEntry { get; init; }
        public string[]? Css { get; init; }
        public string[]? Imports { get; init; }
    }
}
