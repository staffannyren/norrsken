using Metano.Annotations;

namespace Norrsken.Glimt;

/// <summary>State that can be changed. What reads <see cref="Value"/> in a view is updated when it changes.</summary>
[Import("Signal", "@norrsken/glimt")]
public sealed class Signal<T>
{
    internal Signal(T value) => Value = value;

    /// <summary>The current value.</summary>
    public T Value { get; set; }
}

/// <summary>A value that is computed from signals, and only again when one of them has changed.</summary>
[Import("Memo", "@norrsken/glimt")]
public sealed class Memo<T>
{
    internal Memo(T value) => Value = value;

    /// <summary>The current value.</summary>
    public T Value { get; }
}

/// <summary>Functions for values that change. Meant for <c>using static</c>. The server renders once, so there nothing reacts.</summary>
[Ignore]
public static class Reactive
{
    /// <summary>Creates state with a first value.</summary>
    [Import("signal", "@norrsken/glimt")]
    public static Signal<T> Signal<T>(T value) => new(value);

    /// <summary>Creates a computed value.</summary>
    [Import("memo", "@norrsken/glimt")]
    public static Memo<T> Memo<T>(Func<T> compute) => new(compute());

    /// <summary>Runs in the browser when the view is in place, and again when a signal that it read has changed.</summary>
    [Import("effect", "@norrsken/glimt")]
    public static void Effect(Action run) { }

    /// <summary>Runs when the view is removed, or before the surrounding effect runs again.</summary>
    [Import("onCleanup", "@norrsken/glimt")]
    public static void OnCleanup(Action cleanup) { }

    /// <summary>Makes several changes and updates the view once.</summary>
    [Import("batch", "@norrsken/glimt")]
    public static void Batch(Action change) => change();
}
