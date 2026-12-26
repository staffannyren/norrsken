namespace Norrsken;

/// <summary>Settings for <see cref="V8Extensions.AddNorrskenV8"/>.</summary>
public sealed class V8Options
{
    /// <summary>
    /// How many pages can render at the same time. Each renderer is a V8 instance with its own copy of the app,
    /// created the first time it is needed.
    /// </summary>
    public int MaxRenderers { get; set; } = Environment.ProcessorCount;

    /// <summary>How long one page may render before it is stopped.</summary>
    public TimeSpan RenderTimeout { get; set; } = TimeSpan.FromSeconds(5);
}
