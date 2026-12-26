namespace Norrsken.Glimt;

/// <summary>What a component returns.</summary>
public abstract class View
{
    internal View()
    {
    }
}

/// <summary>Something that happened in the browser.</summary>
public abstract class DomEvent
{
    /// <summary>The value of the field that the event is about.</summary>
    public abstract string Value { get; }

    /// <summary>Whether the checkbox that the event is about is checked.</summary>
    public abstract bool Checked { get; }

    /// <summary>The key that was pressed, such as <c>Enter</c> or <c>a</c>.</summary>
    public abstract string Key { get; }

    /// <summary>Stops the browser from doing what it normally does, such as sending a form.</summary>
    public abstract void PreventDefault();
}

/// <summary>
/// JavaScript that the browser runs instead of a static method's C#, for what C# can't do there. It is an expression, and
/// uses the parameters by their names. The server still runs the C#, which must give the same result.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class JavaScriptAttribute(string code) : Attribute
{
    /// <summary>The expression.</summary>
    public string Code { get; } = code;
}
