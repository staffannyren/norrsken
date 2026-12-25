using Metano.Annotations;

namespace Norrsken.Glimt;

/// <summary>What a component returns.</summary>
[Import("View", "@norrsken/glimt")]
public abstract class View
{
    internal View()
    {
    }
}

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
