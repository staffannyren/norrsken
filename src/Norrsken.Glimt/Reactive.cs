using Metano.Annotations;

namespace Norrsken.Glimt;

/// <summary>State that can be changed. What reads <see cref="Value"/> in a view is updated when it changes.</summary>
[Import("Signal", "@norrsken/glimt")]
public abstract class Signal<T>
{
    /// <summary>The current value.</summary>
    public abstract T Value { get; set; }
}

/// <summary>A value that is computed from signals, and only again when one of them has changed.</summary>
[Import("Memo", "@norrsken/glimt")]
public abstract class Memo<T>
{
    /// <summary>The current value.</summary>
    public abstract T Value { get; }
}

/// <summary>SolidJS's reactive functions. Meant for <c>using static</c>.</summary>
[Ignore]
public static class Reactive
{
    /// <summary>Creates state with a first value.</summary>
    [Import("signal", "@norrsken/glimt")]
    public static Signal<T> Signal<T>(T value) => throw null!;

    /// <summary>Creates a computed value.</summary>
    [Import("memo", "@norrsken/glimt")]
    public static Memo<T> Memo<T>(Func<T> compute) => throw null!;

    /// <summary>Runs in the browser when the view is in place, and again when a signal that it read has changed.</summary>
    [Import("createEffect", "solid-js")]
    public static void Effect(Action run) => throw null!;

    /// <summary>Runs when the view is removed, or before the surrounding effect runs again.</summary>
    [Import("onCleanup", "solid-js")]
    public static void OnCleanup(Action cleanup) => throw null!;

    /// <summary>Makes several changes and updates the view once.</summary>
    [Import("batch", "solid-js")]
    public static void Batch(Action change) => throw null!;
}
