namespace Norrsken;

/// <summary>
/// Connects a view model to the page that shows it.
/// </summary>
/// <param name="name">Path of the page's file below <c>Pages/</c>, without extension, such as <c>Orders/Index</c>.</param>
[AttributeUsage(AttributeTargets.Class)]
public sealed class PageAttribute(string name) : Attribute
{
    /// <summary>Path of the page's file below <c>Pages/</c>, without extension.</summary>
    public string Name { get; } = name;

    /// <summary>
    /// Renders the page in V8. A page in C# needs it when it has components from npm, which .NET can't run. Other pages
    /// are always rendered in V8.
    /// </summary>
    public bool UseV8 { get; set; }
}
