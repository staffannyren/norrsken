namespace Norrsken;

/// <summary>Renders pages in React and SolidJS on the server. The package Norrsken.V8 has one.</summary>
public interface IJavaScriptRenderer
{
    /// <summary>Returns the whole document as HTML, and the tags that the browser needs in its head.</summary>
    /// <param name="page">Name of the page, as given to <see cref="PageAttribute"/>.</param>
    /// <param name="propsJson">The view model.</param>
    /// <param name="language">The <c>lang</c> attribute of the document.</param>
    /// <param name="cancellationToken">Ends the wait for a renderer.</param>
    Task<(string Html, string HeadTags)> RenderAsync(string page, string propsJson, string language, CancellationToken cancellationToken);
}
