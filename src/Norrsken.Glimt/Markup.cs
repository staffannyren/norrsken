using System.ComponentModel;
using Metano.Annotations;

namespace Norrsken.Glimt;

/// <summary>What markup can use, and what it is turned into. Meant for <c>using static</c>.</summary>
[Ignore]
public static class Markup
{
    /// <summary>Shows a view for each item. An item that is still there keeps its view.</summary>
    [Import("list", "@norrsken/glimt")]
    public static View For<T>(Func<IEnumerable<T>> items, Func<T, View> render) => new Server.List<T>(items, render);

    /// <summary>Sets the title of the page.</summary>
    [Import("title", "@norrsken/glimt")]
    public static View Title(View children) => new Server.Title(children);

    /// <summary>An id that is the same on the server as in the browser, for example to connect a label to a field.</summary>
    [Import("uniqueId", "@norrsken/glimt")]
    public static string UniqueId() => Server.NextId();

    // The rest is for the generated code.

    /// <summary>What a component tag is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Import("component", "@norrsken/glimt")]
    public static View Component(Func<View> component) => new Server.Component(component);

    /// <summary>What markup is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Import("create", "@norrsken/glimt")]
    public static View Create(Template template, params Func<object?>[] holes) => new Server.Markup(template, holes);

    /// <summary>What a hole with a choice between views is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Import("when", "@norrsken/glimt")]
    public static object? When(Func<bool> condition, Func<object?> then, Func<object?> otherwise) =>
        condition() ? then() : otherwise();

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

    /// <summary>What an event handler is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Emit("$0")]
    public static object On(Action handler) => handler;

    /// <summary>What an event handler is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Emit("$0")]
    public static object On(Action<DomEvent> handler) => handler;
}
