namespace Norrsken;

/// <summary>A React page could not be rendered on the server.</summary>
public sealed class PageRenderException(string page, string details, Exception inner)
    : Exception($"The page '{page}' could not be rendered. {details}", inner)
{
    /// <summary>Name of the page, as given to <see cref="PageAttribute"/>.</summary>
    public string Page { get; } = page;
}
