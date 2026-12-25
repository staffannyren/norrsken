using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace Norrsken;

/// <summary>
/// Knows which JavaScript and CSS files a page needs, from the manifest that Vite writes.
/// </summary>
internal sealed class ClientAssets
{
    public const string RequestPath = "/norrsken";

    private readonly Lazy<Dictionary<string, Chunk>> _manifest;
    private readonly string _metafile;

    public ClientAssets(IOptions<NorrskenOptions> options, IWebHostEnvironment environment)
    {
        Directory = Path.Combine(environment.ContentRootPath, options.Value.BuildPath, "client");
        _metafile = Path.Combine(Directory, "meta.json");
        _manifest = new(() => File.Exists(_metafile) ? ReadMetafile() : JsonSerializer.Deserialize<Dictionary<string, Chunk>>(
            File.ReadAllText(Path.Combine(Directory, ".vite", "manifest.json")), JsonSerializerOptions.Web)!);
    }

    public string Directory { get; }

    /// <summary>Reads what esbuild tells about a build of pages in C#, as if Vite had written it.</summary>
    private Dictionary<string, Chunk> ReadMetafile()
    {
        const string Pages = "obj/glimt/Pages/";
        var outputs = JsonSerializer.Deserialize<Metafile>(File.ReadAllText(_metafile), JsonSerializerOptions.Web)!.Outputs;
        return outputs.Where(o => o.Key.EndsWith(".js")).ToDictionary(
            // What a page imports when it needs it also has an entry point.
            o => o.Value.EntryPoint?.StartsWith(Pages) is true ? o.Value.EntryPoint[(Pages.Length - "Pages/".Length)..] : o.Key,
            o => new Chunk
            {
                File = Name(o.Key),
                Css = o.Value.CssBundle is { } css ? [Name(css)] : [],
                Imports = [.. o.Value.Imports.Where(i => i.Kind == "import-statement").Select(i => i.Path)],
            });

        static string Name(string path) => path[path.LastIndexOf("assets/", StringComparison.Ordinal)..];
    }

    /// <summary>The tags that belong in the document's head for the given page.</summary>
    public string HeadTags(string page)
    {
        var chunks = new List<Chunk>();
        if (_manifest.Value.ContainsKey($"Pages/{page}.ts"))
        {
            // A page in C# is its own entry.
            Collect($"Pages/{page}.ts", chunks);
        }
        else
        {
            Collect(_manifest.Value.First(c => c.Value.IsEntry).Key, chunks);
            Collect($"Pages/{page}.tsx", chunks);
        }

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

    private static string Url(string file) => HtmlEncoder.Default.Encode($"{RequestPath}/{file}");

    private sealed record Metafile(Dictionary<string, MetafileOutput> Outputs);

    private sealed record MetafileOutput(string? EntryPoint, string? CssBundle, MetafileImport[] Imports);

    private sealed record MetafileImport(string Path, string Kind);

    private sealed class Chunk
    {
        public required string File { get; init; }
        public bool IsEntry { get; init; }
        public string[]? Css { get; init; }
        public string[]? Imports { get; init; }
    }
}
