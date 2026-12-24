namespace Solid;

/// <summary>A value that computations can depend on. Reading <see cref="Value"/> subscribes the one that runs.</summary>
public abstract class Readable
{
    internal readonly HashSet<Computation> Observers = [];

    internal abstract object? Untyped { get; }

    /// <summary>Makes sure the value is current. Only a memo has work to do.</summary>
    internal virtual void Refresh() { }

    private protected void Track()
    {
        if (Reactive.Observer is { } observer)
        {
            observer.Sources.Add(this);
            Observers.Add(observer);
        }
    }

    private protected void NotifyObservers()
    {
        foreach (var observer in Observers.ToArray())
        {
            observer.Mark(Freshness.Dirty);
        }
    }
}

/// <summary>State that can be changed.</summary>
public sealed class Signal<T>(T value) : Readable
{
    private T _value = value;

    public T Value
    {
        get
        {
            Track();
            return _value;
        }
        set
        {
            if (EqualityComparer<T>.Default.Equals(_value, value))
            {
                return;
            }

            _value = value;
            Reactive.Batch(NotifyObservers);
        }
    }

    internal override object? Untyped => Value;
}

/// <summary>A value computed from others. It runs again only when something it read has changed.</summary>
public sealed class Memo<T> : Readable
{
    private readonly Computation _computation;
    private T _value = default!;

    internal Memo(Func<T> compute)
    {
        _computation = new Computation(
            () =>
            {
                var value = compute();
                if (!EqualityComparer<T>.Default.Equals(_value, value))
                {
                    _value = value;
                    NotifyObservers();
                }
            },
            this);
    }

    public T Value
    {
        get
        {
            Track();
            Refresh();
            return _value;
        }
    }

    internal override object? Untyped => Value;

    internal override void Refresh() => _computation.Refresh();
}

internal enum Freshness
{
    Clean,

    /// <summary>A memo further up may have changed.</summary>
    Check,
    Dirty,
}

/// <summary>Owns the computations and cleanups that are created while it runs.</summary>
internal class Owner
{
    private readonly List<Action> _cleanups = [];

    public void OnCleanup(Action cleanup) => _cleanups.Add(cleanup);

    public virtual void Dispose()
    {
        for (var i = _cleanups.Count - 1; i >= 0; i--)
        {
            _cleanups[i]();
        }

        _cleanups.Clear();
    }
}

/// <summary>The function behind an effect, or behind a memo when <paramref name="memo"/> is given.</summary>
internal sealed class Computation(Action run, Readable? memo) : Owner
{
    private Freshness _state = Freshness.Dirty;
    private bool _disposed;

    public HashSet<Readable> Sources { get; } = [];

    public void Mark(Freshness state)
    {
        if (_state >= state || _disposed)
        {
            return;
        }

        var wasClean = _state == Freshness.Clean;
        _state = state;
        if (!wasClean)
        {
            return;
        }

        if (memo is null)
        {
            Reactive.Queue.Enqueue(this);
            return;
        }

        foreach (var observer in memo.Observers.ToArray())
        {
            observer.Mark(Freshness.Check);
        }
    }

    public void Refresh()
    {
        if (_disposed)
        {
            return;
        }

        if (_state == Freshness.Check)
        {
            foreach (var source in Sources.ToArray())
            {
                source.Refresh();
                if (_state == Freshness.Dirty)
                {
                    break;
                }
            }
        }

        if (_state == Freshness.Dirty)
        {
            Reset();
            _state = Freshness.Clean;
            Reactive.RunWith(this, this, run);
        }

        _state = Freshness.Clean;
    }

    public override void Dispose()
    {
        _disposed = true;
        Reset();
    }

    private void Reset()
    {
        base.Dispose();
        foreach (var source in Sources)
        {
            source.Observers.Remove(this);
        }

        Sources.Clear();
    }
}

/// <summary>The reactive functions. Meant for <c>using static</c>.</summary>
public static class Reactive
{
    [ThreadStatic] private static Owner? _owner;
    [ThreadStatic] private static Computation? _observer;
    [ThreadStatic] private static Queue<Computation>? _queue;
    [ThreadStatic] private static int _batchDepth;

    internal static Computation? Observer => _observer;
    internal static Queue<Computation> Queue => _queue ??= new();

    public static Signal<T> Signal<T>(T value) => new(value);

    public static Memo<T> Memo<T>(Func<T> compute) => new(compute);

    /// <summary>Runs now, and again each time something it read has changed.</summary>
    public static void Effect(Action run)
    {
        var effect = new Computation(run, null);
        _owner?.OnCleanup(effect.Dispose);
        effect.Refresh();
    }

    /// <summary>Runs when the surrounding effect runs again, or when the surrounding view is removed.</summary>
    public static void OnCleanup(Action cleanup) => _owner?.OnCleanup(cleanup);

    /// <summary>Holds back effects until all changes are made.</summary>
    public static void Batch(Action change)
    {
        _batchDepth++;
        try
        {
            change();
            if (_batchDepth == 1)
            {
                while (Queue.TryDequeue(out var effect))
                {
                    effect.Refresh();
                }
            }
        }
        finally
        {
            _batchDepth--;
        }
    }

    /// <summary>Reads without subscribing.</summary>
    public static void Untrack(Action run) => RunWith(_owner, null, run);

    /// <summary>Runs in a scope of its own, which the returned action removes.</summary>
    internal static Owner Root(Action run)
    {
        var owner = new Owner();
        RunWith(owner, null, run);
        return owner;
    }

    internal static void RunWith(Owner? owner, Computation? observer, Action run)
    {
        var (previousOwner, previousObserver) = (_owner, _observer);
        (_owner, _observer) = (owner, observer);
        try
        {
            run();
        }
        finally
        {
            (_owner, _observer) = (previousOwner, previousObserver);
        }
    }
}
