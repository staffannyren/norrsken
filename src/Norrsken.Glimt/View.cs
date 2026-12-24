using Metano.Annotations;

namespace Norrsken.Glimt;

/// <summary>What a component returns. The code runs in the browser and in V8 on the server, never in .NET.</summary>
[Import("View", "@norrsken/glimt")]
public abstract class View;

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
