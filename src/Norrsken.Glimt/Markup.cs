using System.ComponentModel;
using Metano.Annotations;

namespace Norrsken.Glimt;

/// <summary>What markup can use, and what it is turned into. Meant for <c>using static</c>.</summary>
[Ignore]
public static class Markup
{
    /// <summary>Shows a view for each item. An item that is still there keeps its view.</summary>
    [Import("list", "@norrsken/glimt")]
    public static View For<T>(Func<IEnumerable<T>> items, Func<T, View> render) => throw null!;

    /// <summary>Sets the title of the page.</summary>
    [Import("title", "@norrsken/glimt")]
    public static View Title(View children) => throw null!;

    /// <summary>An id that is the same on the server as in the browser, for example to connect a label to a field.</summary>
    [Import("createUniqueId", "solid-js")]
    public static string UniqueId() => throw null!;

    /// <summary>What a component tag is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Import("component", "@norrsken/glimt")]
    public static View Component(Func<View> component) => throw null!;

    // The overloads let a signal stand in a hole without .Value, and give a lambda in a hole its type.

    /// <summary>What a hole is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Emit("$0.value")]
    public static object? Show<T>(Signal<T> signal) => throw null!;

    /// <summary>What a hole is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Emit("$0.value")]
    public static object? Show<T>(Memo<T> memo) => throw null!;

    /// <summary>What a hole is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Emit("$0")]
    public static object? Show(object? value) => throw null!;

    /// <summary>What the value of an attribute is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Import("attribute", "@norrsken/glimt")]
    public static object? Attribute(object? value) => throw null!;

    /// <summary>What an event handler is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Emit("$0")]
    public static object On(Action handler) => throw null!;

    /// <summary>What an event handler is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Emit("$0")]
    public static object On(Action<DomEvent> handler) => throw null!;
}
