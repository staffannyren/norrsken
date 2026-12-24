using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;

namespace Solid;

/// <summary>What happened in the browser. <paramref name="Value"/> is the value of the element, if it has one.</summary>
public sealed record DomEvent(string Value);

/// <summary>A template with the values for its holes. A component is a method that returns one.</summary>
public sealed class View
{
    internal View(Template template, object?[] values) => (Template, Values) = (template, values);

    public Template Template { get; }

    internal object?[] Values { get; }

    /// <summary>Renders once to HTML, for the server.</summary>
    public string ToHtml()
    {
        var html = new StringBuilder();
        Reactive.Root(() => Write(html));
        return html.ToString();
    }

    private void Write(StringBuilder html)
    {
        for (var i = 0; i < Values.Length; i++)
        {
            html.Append(Template.Parts[i]);
            var hole = Template.Holes[i];
            if (hole.Attribute is null)
            {
                WriteContent(html, Values[i]);
            }
            else if (hole.Event is null && Content.AttributeValue(Content.Read(Values[i])) is { } value)
            {
                html.Append($"{hole.Attribute}=\"{WebUtility.HtmlEncode(value)}\"");
            }
        }

        html.Append(Template.Parts[^1]);
    }

    private static void WriteContent(StringBuilder html, object? value)
    {
        switch (Content.Read(value))
        {
            case View view:
                view.Write(html);
                break;
            case IList list:
                foreach (var item in list.Items())
                {
                    list.Render(item).Write(html);
                }

                break;
            case var other:
                html.Append(WebUtility.HtmlEncode(Content.Text(other)));
                break;
        }
    }
}

/// <summary>Turns the values in holes into what the document can show.</summary>
internal static class Content
{
    public static bool IsDynamic(object? value) => value is Readable or Func<object?>;

    public static object? Read(object? value) => value switch
    {
        Readable readable => Read(readable.Untyped),
        Func<object?> function => Read(function()),
        _ => value,
    };

    public static string Text(object? value) => value switch
    {
        null or bool => "",
        IFormattable formattable => formattable.ToString(null, CultureInfo.CurrentCulture),
        _ => value.ToString() ?? "",
    };

    /// <summary>Null means that the attribute is left out.</summary>
    public static string? AttributeValue(object? value) => value switch
    {
        null or false => null,
        true => "",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };
}

/// <summary>Collects the parts of <c>Html($"...")</c>. The overloads decide what a lambda in a hole means.</summary>
[InterpolatedStringHandler]
public sealed class HtmlHandler
{
    private readonly List<string> _literals = [""];
    private readonly List<object?> _values = [];

    public HtmlHandler(int literalLength, int formattedCount) { }

    public void AppendLiteral([StringSyntax("Html")] string value) => _literals[^1] += value;

    public void AppendFormatted(object? value) => Add(value);

    /// <summary>A value that is computed again when a signal it reads has changed.</summary>
    public void AppendFormatted(Func<object?> value) => Add(value);

    public void AppendFormatted(Action handler) => Add(handler);

    public void AppendFormatted(Action<DomEvent> handler) => Add(handler);

    internal View Build() => new(Template.Get(_literals), [.. _values]);

    private void Add(object? value)
    {
        _values.Add(value);
        _literals.Add("");
    }
}

internal interface IList
{
    IEnumerable<object> Items();

    View Render(object item);
}

/// <summary>The view functions. Meant for <c>using static</c>.</summary>
public static class Markup
{
    public static View Html(HtmlHandler html) => html.Build();

    /// <summary>Runs a component without subscribing the surrounding hole to what the component reads.</summary>
    public static View Component(Func<View> component)
    {
        View? view = null;
        Reactive.Untrack(() => view = component());
        return view!;
    }

    /// <summary>
    /// Shows one view per item. An item that is still there keeps its view, so the items must be different from each other.
    /// </summary>
    public static object For<T>(Func<IEnumerable<T>> items, Func<T, View> render) where T : notnull =>
        new List<T>(items, render);

    private sealed class List<T>(Func<IEnumerable<T>> items, Func<T, View> render) : IList where T : notnull
    {
        public IEnumerable<object> Items() => items().Cast<object>();

        public View Render(object item) => render((T)item);
    }
}
