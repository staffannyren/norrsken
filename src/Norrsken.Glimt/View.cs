using Metano.Annotations;

namespace Norrsken.Glimt;

/// <summary>What a component returns.</summary>
[Import("View", "@norrsken/glimt")]
public sealed class View
{
    /// <summary>What SolidJS calls undefined.</summary>
    internal static readonly View Nothing = new(null);

    internal View(object? content) => Content = content;

    /// <summary>A <see cref="Html"/>, a list of views, or a value to show as text.</summary>
    internal object? Content { get; }

    internal sealed record Html(string Text);
}

/// <summary>Something that happened in the browser.</summary>
[Import("DomEvent", "@norrsken/glimt")]
public abstract class DomEvent
{
    /// <summary>The value of the field that the event is about.</summary>
    public abstract string Value { [Emit("($0.currentTarget as HTMLInputElement).value")] get; }

    /// <summary>Stops the browser from doing what it normally does, such as sending a form.</summary>
    [Name("preventDefault")]
    public abstract void PreventDefault();
}
