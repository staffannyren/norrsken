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

    /// <summary>How long V8 may render one page before it is stopped. A page that .NET renders isn't stopped.</summary>
    public TimeSpan RenderTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Renders every page in V8, also those that .NET can render. It is the way out if the two should ever differ.
    /// </summary>
    public bool UseV8 { get; set; }
}
