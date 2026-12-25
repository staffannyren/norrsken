namespace Norrsken.Glimt;

/// <summary>State that can be changed. What reads <see cref="Value"/> in a view is updated when it changes.</summary>
public sealed class Signal<T>
{
    internal Signal(T value) => Value = value;

    /// <summary>The current value.</summary>
    public T Value { get; set; }
}

/// <summary>A value that is computed from signals, and only again when one of them has changed.</summary>
public sealed class Memo<T>
{
    internal Memo(T value) => Value = value;

    /// <summary>The current value.</summary>
    public T Value { get; }
}

/// <summary>Functions for values that change. Meant for <c>using static</c>. The server renders once, so there nothing reacts.</summary>
public static class Reactive
{
    /// <summary>Creates state with a first value.</summary>
    public static Signal<T> Signal<T>(T value) => new(value);

    /// <summary>Creates a computed value.</summary>
    public static Memo<T> Memo<T>(Func<T> compute) => new(compute());

    /// <summary>Runs in the browser when the view is in place, and again when a signal that it read has changed.</summary>
    public static void Effect(Action run) { }

    /// <summary>Runs when the view is removed, or before the surrounding effect runs again.</summary>
    public static void OnCleanup(Action cleanup) { }

    /// <summary>Makes several changes and updates the view once.</summary>
    public static void Batch(Action change) => change();
}
