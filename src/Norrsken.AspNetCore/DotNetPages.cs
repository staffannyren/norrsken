using System.Collections.Concurrent;
using System.ComponentModel;
using System.Reflection;
using System.Reflection.Metadata;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;

[assembly: MetadataUpdateHandler(typeof(Norrsken.DotNetPages))]

namespace Norrsken;

/// <summary>A page that .NET renders. Generated code implements it.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IDotNetPage
{
    /// <summary>Returns the whole document as HTML. It must be what the page's JavaScript expects to take over.</summary>
    string Render(object model, string language);

    /// <summary>Returns what the page's JavaScript needs of the view model as JSON, safe to place inside HTML.</summary>
    string Json(object model);

    /// <summary>The files that the browser needs. The first one starts the page.</summary>
    IReadOnlyList<PageAsset> Assets();
}

/// <summary>A file for the browser that is in the app itself.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class PageAsset(string name, string extension, string content)
{
    /// <summary>What is in the file.</summary>
    public byte[] Content { get; } = Encoding.UTF8.GetBytes(content);

    /// <summary>The name, with a hash of the content so that browsers can keep the file.</summary>
    public string File => field ??= $"{name}-{Convert.ToHexStringLower(SHA256.HashData(Content))[..10]}.{extension}";

    internal bool IsStyle => extension == "css";
}

/// <summary>Tells which page shows a view model in the same assembly. Generated code has it.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class DotNetPageAttribute(Type model, Type page) : Attribute
{
    /// <summary>The type of the view model.</summary>
    public Type Model { get; } = model;

    /// <summary>A type that implements <see cref="IDotNetPage"/>.</summary>
    public Type Page { get; } = page;
}

/// <summary>Finds the pages that .NET renders, and their files.</summary>
internal sealed class DotNetPages(IWebHostEnvironment environment)
{
    /// <summary>Goes up when <c>dotnet watch</c> has changed the running app.</summary>
    private static int s_version;

    private volatile Known? _known;

    public bool Any => Current.Pages.Count > 0;

    public DotNetPage? Find(Type model) => Current.Pages.GetValueOrDefault(model);

    public PageAsset? FindFile(string name) => Current.Files.GetValueOrDefault(name);

    private Known Current
    {
        get
        {
            var version = s_version;
            return _known is { } known && known.Version == version ? known : _known = Read(version);
        }
    }

    internal static void ClearCache(Type[]? _) => Interlocked.Increment(ref s_version);

    private Known Read(int version)
    {
        var pages = AppAssemblies.Of(environment)
            .SelectMany(a => a.GetCustomAttributes<DotNetPageAttribute>())
            // dotnet watch adds a changed page's attribute again, and keeps the first.
            .GroupBy(a => a.Model)
            .ToDictionary(g => g.Key, g =>
            {
                var page = (IDotNetPage)Activator.CreateInstance(g.Last().Page)!;
                return new DotNetPage(page, page.Assets());
            });
        var files = pages.Values.SelectMany(p => p.Assets).DistinctBy(a => a.File).ToDictionary(a => a.File);
        return new(version, pages, files);
    }

    private sealed record Known(int Version, Dictionary<Type, DotNetPage> Pages, Dictionary<string, PageAsset> Files);
}

/// <summary>A page that .NET renders, and its files.</summary>
internal sealed record DotNetPage(IDotNetPage Page, IReadOnlyList<PageAsset> Assets)
{
    /// <summary>The tags that belong in the document's head.</summary>
    public string HeadTags { get; } = string.Concat(
        [
            .. Assets.Where(a => a.IsStyle).Select(a => $"<link rel=\"stylesheet\" href=\"{NorrskenExtensions.RequestPath}/{a.File}\">"),
            // The page imports the others. Preloading them saves a round trip.
            .. Assets.Skip(1).Where(a => !a.IsStyle).Select(a => $"<link rel=\"modulepreload\" href=\"{NorrskenExtensions.RequestPath}/{a.File}\">"),
            $"<script type=\"module\" src=\"{NorrskenExtensions.RequestPath}/{Assets[0].File}\"></script>",
        ]);
}

/// <summary>Finds the assemblies that can have view models: the app, and what it references that uses Norrsken.</summary>
internal static class AppAssemblies
{
    // They stay the same while the app runs, and can't always be asked again after a change by dotnet watch.
    private static readonly ConcurrentDictionary<string, Assembly[]> s_known = new();

    public static Assembly[] Of(IWebHostEnvironment environment) => s_known.GetOrAdd(environment.ApplicationName, name =>
    {
        var norrsken = typeof(PageAttribute).Assembly.GetName().Name;
        var app = Assembly.Load(name);
        return
        [
            app,
            .. app.GetReferencedAssemblies()
                .Where(reference => reference.Name != norrsken)
                .Select(TryLoad).OfType<Assembly>()
                .Where(assembly => assembly.GetReferencedAssemblies().Any(reference => reference.Name == norrsken)),
        ];
    });

    private static Assembly? TryLoad(AssemblyName name)
    {
        try
        {
            return Assembly.Load(name);
        }
        catch (IOException)
        {
            // What isn't there can't have been used.
            return null;
        }
    }
}
