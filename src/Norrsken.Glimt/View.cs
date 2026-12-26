using System.Collections;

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
/// Attributes for an element, made by a library. Write <c>{...attributes}</c> in the tag to use them. In the browser they
/// are an object in JavaScript, which can have event handlers too.
/// </summary>
public sealed class Attributes : IEnumerable<KeyValuePair<string, object?>>
{
    private readonly List<KeyValuePair<string, object?>> _values;

    /// <summary>No attributes.</summary>
    public Attributes() => _values = [];

    /// <summary>The same attributes as another has, to add more to.</summary>
    public Attributes(Attributes others) => _values = [.. others._values];

    /// <summary>Adds an attribute. It is left out when the value is null or false, and has no value when it is true.</summary>
    public object? this[string name]
    {
        set => _values.Add(new(name, value));
    }

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => _values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// JavaScript that the browser runs instead of a method's C#, for what C# can't do there. It is an expression, and uses the
/// parameters by their names and the object as <c>self</c>. The server still runs the C#, which must give the same result.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property)]
public sealed class JavaScriptAttribute(string code) : Attribute
{
    /// <summary>The expression.</summary>
    public string Code { get; } = code;
}

/// <summary>
/// Tells that the assembly has a JavaScript file, embedded as <c>name.js</c>. What it exports can be used as <c>name.</c> in
/// <see cref="JavaScriptAttribute"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class JavaScriptModuleAttribute(string name) : Attribute
{
    /// <summary>The name of the file, without extension.</summary>
    public string Name { get; } = name;

    /// <summary>
    /// Sends the file to the browser without comments and indentation. Don't use it when a text in the JavaScript has a line
    /// that starts with spaces or looks like a comment.
    /// </summary>
    public bool IsCompact { get; set; }
}
