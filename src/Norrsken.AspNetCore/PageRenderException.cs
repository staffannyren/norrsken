namespace Norrsken;

/// <summary>A page could not be rendered on the server.</summary>
public sealed class PageRenderException(string page, string details, Exception? inner = null)
    : Exception($"The page '{page}' could not be rendered. {details}", inner)
{
    /// <summary>Name of the page, as given to <see cref="PageAttribute"/>.</summary>
    public string Page { get; } = page;

    /// <summary>
    /// During development, what a document with the error needs in its head to reload when the page is saved.
    /// </summary>
    internal string? ReloadTags { get; init; }
}
