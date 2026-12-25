using System.Collections.Concurrent;
using System.ComponentModel;
using System.Reflection;
using System.Text.Json.Serialization.Metadata;

namespace Norrsken;

/// <summary>A page that .NET can render without V8. Generated code implements it.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IDotNetPage
{
    /// <summary>Returns the whole document as HTML. It must be what the page's JavaScript expects to take over.</summary>
    string Render(object model, string language);

    /// <summary>How the page's JavaScript reads the view model.</summary>
    JsonTypeInfo Json { get; }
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

/// <summary>Finds the pages that .NET can render.</summary>
internal sealed class DotNetPages
{
    private readonly ConcurrentDictionary<Type, IDotNetPage?> _pages = new();

    public IDotNetPage? Find(Type model) => _pages.GetOrAdd(model, static model =>
        model.Assembly.GetCustomAttributes<DotNetPageAttribute>().FirstOrDefault(a => a.Model == model) is { } attribute
            ? (IDotNetPage)Activator.CreateInstance(attribute.Page)!
            : null);
}
