using System.ComponentModel;

namespace Norrsken.Glimt;

/// <summary>What markup can use, and what it is turned into. Meant for <c>using static</c>.</summary>
public static class Markup
{
    /// <summary>Shows a view for each item. An item that is still there keeps its view.</summary>
    public static View For<T>(Func<IEnumerable<T>> items, Func<T, View> render) => new Server.List<T>(items, render);

    /// <summary>Sets the title of the page.</summary>
    public static View Title(View children) => new Server.Title(children);

    /// <summary>An id that is the same on the server as in the browser, for example to connect a label to a field.</summary>
    public static string UniqueId() => Server.NextId();

    // The rest is for the generated code.

    /// <summary>What a component tag is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static View Component(Func<View> component) => new Server.Component(component);

    /// <summary>What markup is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static View Create(Template template, params Func<object?>[] holes) => new Server.Markup(template, holes);

    /// <summary>What a hole with a choice between views is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static object? When(Func<bool> condition, Func<object?> then, Func<object?> otherwise) =>
        condition() ? then() : otherwise();

    // The overloads let a signal stand in a hole without .Value, and give a lambda in a hole its type.

    /// <summary>What a hole is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static object? Show<T>(Signal<T> signal) => signal.Value;

    /// <summary>What a hole is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static object? Show<T>(Memo<T> memo) => memo.Value;

    /// <summary>What a hole is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static object? Show(object? value) => value;

    /// <summary>What <c>{...attributes}</c> is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static object? Spread(Attributes? attributes) => attributes;

    /// <summary>What an event handler is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static object On(Action handler) => handler;

    /// <summary>What an event handler is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static object On(Action<DomEvent> handler) => handler;

    /// <summary>What an event handler is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static object On(Func<Task> handler) => handler;

    /// <summary>What an event handler is turned into.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static object On(Func<DomEvent, Task> handler) => handler;
}
