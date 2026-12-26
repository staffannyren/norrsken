namespace Norrsken;

/// <summary>Settings for <see cref="NorrskenExtensions.AddNorrsken"/>.</summary>
public sealed class NorrskenOptions
{
    /// <summary>Folder with the client build, relative to the content root.</summary>
    public string BuildPath { get; set; } = "dist";

    /// <summary>The <c>lang</c> attribute of the document.</summary>
    public string Language { get; set; } = "en";
}
