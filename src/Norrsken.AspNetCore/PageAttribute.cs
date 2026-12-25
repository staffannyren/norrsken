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
}
