namespace Norrsken;

/// <summary>Settings for <see cref="NorrskenExtensions.AddNorrsken"/>.</summary>
public sealed class NorrskenOptions
{
    /// <summary>Folder that Vite builds to, relative to the content root.</summary>
    public string BuildPath { get; set; } = "dist";

    /// <summary>The <c>lang</c> attribute of the document.</summary>
    public string Language { get; set; } = "en";

    /// <summary>
    /// How many pages can render at the same time. Each renderer is a V8 instance with its own copy of the app,
    /// created the first time it is needed.
    /// </summary>
    public int MaxRenderers { get; set; } = Environment.ProcessorCount;

    /// <summary>How long one page may render before it is stopped.</summary>
    public TimeSpan RenderTimeout { get; set; } = TimeSpan.FromSeconds(5);

    internal Dictionary<Type, Func<object, string, string>> Renderers { get; } = [];

    /// <summary>
    /// Renders the page for a view model in .NET instead of in V8. The HTML must be what the page's JavaScript expects.
    /// </summary>
    /// <param name="render">Gets the view model and the language, and returns the whole document.</param>
    public void RenderWith<TModel>(Func<TModel, string, string> render) =>
        Renderers[typeof(TModel)] = (model, language) => render((TModel)model, language);
}
