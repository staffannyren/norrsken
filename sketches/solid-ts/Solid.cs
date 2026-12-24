using Metano.Annotations;

[assembly: TranspileAssembly]

// What C# needs to know about SolidJS. The code behind it is in web/src/solid.ts.
namespace Solid;

[Import("View", "#solid")]
public abstract class View;

[Import("DomEvent", "#solid")]
public abstract class DomEvent
{
    public abstract string Value { [Emit("($0.currentTarget as HTMLInputElement).value")] get; }
}

[Import("Signal", "#solid")]
public abstract class Signal<T>
{
    public abstract T Value { get; set; }
}

[Import("Memo", "#solid")]
public abstract class Memo<T>
{
    public abstract T Value { get; }
}

[Ignore]
public static class Reactive
{
    [Import("signal", "#solid")] public static Signal<T> Signal<T>(T value) => throw null!;
    [Import("memo", "#solid")] public static Memo<T> Memo<T>(Func<T> compute) => throw null!;
    [Import("createEffect", "solid-js")] public static void Effect(Action run) => throw null!;
    [Import("onCleanup", "solid-js")] public static void OnCleanup(Action cleanup) => throw null!;
    [Import("batch", "solid-js")] public static void Batch(Action change) => throw null!;
}

[Ignore]
public static class Markup
{
    [Import("component", "#solid")] public static View Component(Func<View> component) => throw null!;

    [Import("list", "#solid")]
    public static View For<T>(Func<IEnumerable<T>> items, Func<T, View> render) => throw null!;

    // The overloads let a signal stand in a hole without .Value, and give a lambda in a hole its type.
    [Emit("$0.value")] public static object? Show<T>(Signal<T> signal) => throw null!;
    [Emit("$0.value")] public static object? Show<T>(Memo<T> memo) => throw null!;
    [Emit("$0()")] public static object? Show(Func<object?> value) => throw null!;
    [Emit("$0")] public static object? Show(object? value) => throw null!;
    [Import("attribute", "#solid")] public static object? Attribute(object? value) => throw null!;
    [Emit("$0")] public static object On(Action handler) => throw null!;
    [Emit("$0")] public static object On(Action<DomEvent> handler) => throw null!;
}
