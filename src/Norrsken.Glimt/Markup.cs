using System.ComponentModel;
using Metano.Annotations;

namespace Norrsken.Glimt;

/// <summary>What markup can use, and what it is turned into. Meant for <c>using static</c>.</summary>
[Ignore]
public static class Markup
{
    /// <summary>Shows a view for each item. An item that is still there keeps its view.</summary>
    [Import("list", "@norrsken/glimt")]
    public static View For<T>(Func<IEnumerable<T>> items, Func<T, View> render) => Server.For(items, render);

    /// <summary>Sets the title of the page.</summary>
    [Import("title", "@norrsken/glimt")]
    public static View Title(View children) => Server.Title(children);

    /// <summary>An id that is the same on the server as in the browser, for example to connect a label to a field.</summary>
    [Import("createUniqueId", "solid-js")]
    public static string UniqueId() => Server.NextId();

    /// <summary>What a component tag is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Import("component", "@norrsken/glimt")]
    public static View Component(Func<View> component) => Server.Component(component);

    /// <summary>What SolidJS finds an element from the server with. It has no part in the browser's code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Emit("''")]
    public static string Key() => $" data-hk=\"{Server.NextId()}\"";

    /// <summary>Hides from SolidJS's compiler that a value may be constant.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Import("value", "@norrsken/glimt")]
    public static object? Value(object? value) => value;

    // The overloads let a signal stand in a hole without .Value, and give a lambda in a hole its type.

    /// <summary>What a hole is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Emit("$0.value")]
    public static object? Show<T>(Signal<T> signal) => signal.Value;

    /// <summary>What a hole is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Emit("$0.value")]
    public static object? Show<T>(Memo<T> memo) => memo.Value;

    /// <summary>What a hole is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Emit("$0")]
    public static object? Show(object? value) => value;

    /// <summary>What the value of an attribute is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Import("attribute", "@norrsken/glimt")]
    public static object? Attribute(object? value) => value;

    /// <summary>What an event handler is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Emit("$0")]
    public static object On(Action handler) => handler;

    /// <summary>What an event handler is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Emit("$0")]
    public static object On(Action<DomEvent> handler) => handler;
}
