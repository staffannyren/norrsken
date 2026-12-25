using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text;
using Metano.Annotations;

namespace Norrsken.Glimt;

/// <summary>
/// Renders views to HTML. client/view.ts takes over the HTML in the browser, and describes how it is marked. The two must
/// go through a page in the same order and agree on every node.
/// </summary>
[Ignore]
[EditorBrowsable(EditorBrowsableState.Never)]
public static class Server
{
    // Keeps clicks until client/view.ts is ready for them.
    private const string EarlyClicks =
        "<script>glimtClicks=[];addEventListener('click',glimtClicks.add=e=>glimtClicks.push(e),true)</script>";

    // A page renders on one thread from start to end.
    [ThreadStatic]
    private static HtmlOutput? _current;

    /// <summary>Renders a page to a whole document.</summary>
    public static string Document(string language, Func<View> page)
    {
        var previous = _current;
        var body = _current = new();
        try
        {
            body.Hole(page, marks: false);
            return $"<html lang=\"{HtmlOutput.Escape(language)}\"><head>{EarlyClicks}{body.Title}</head><body><div id=\"root\">{body}</div></body></html>";
        }
        finally
        {
            _current = previous;
        }
    }

    internal static string NextId() =>
        _current is { } output
            ? string.Create(CultureInfo.InvariantCulture, $"g{output.Ids++}")
            : throw new InvalidOperationException("UniqueId can only be used while a page is rendered.");

    internal sealed class Markup(Template template, Func<object?>[] holes) : View
    {
        public bool IsElement => template.IsElement;
        public void Write(HtmlOutput output) => template.Write(output, holes);
    }

    internal sealed class Component(Func<View> render) : View
    {
        public View? Render() => render();
    }

    internal sealed class Title(View? children) : View
    {
        public View? Children => children;
    }

    internal abstract class List : View
    {
        public abstract IEnumerable<View?> Rows();
    }

    internal sealed class List<T>(Func<IEnumerable<T>> items, Func<T, View> render) : List
    {
        public override IEnumerable<View?> Rows() => items().Select(render);
    }
}

/// <summary>A piece of markup, without what is in its holes.</summary>
/// <param name="isElement">Whether it is one element, and not several nodes.</param>
/// <param name="write">Writes it as HTML.</param>
[Ignore]
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class Template(bool isElement, Action<HtmlOutput, Func<object?>[]> write)
{
    internal bool IsElement => isElement;
    internal void Write(HtmlOutput output, Func<object?>[] holes) => write(output, holes);
}

/// <summary>Writes the HTML of a page. The generated code calls it.</summary>
[Ignore]
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class HtmlOutput
{
    private readonly StringBuilder _html = new();
    private bool _inTitle;

    internal HtmlOutput()
    {
    }

    internal int Ids { get; set; }

    /// <summary>The title element. The last title on the page is the one that counts.</summary>
    internal string? Title { get; private set; }

    /// <inheritdoc />
    public override string ToString() => _html.ToString();

    /// <summary>Writes HTML as it is.</summary>
    public void Html(string html) => _html.Append(html);

    /// <summary>Writes what is in an element.</summary>
    /// <param name="hole">Gives the content.</param>
    /// <param name="marks">Whether the browser needs to see where the content starts and ends.</param>
    public void Hole(Func<object?> hole, bool marks)
    {
        Start(marks);
        Content(Resolve(hole()));
        End(marks);
    }

    /// <summary>Writes an attribute, or nothing when the value is null.</summary>
    public void Attribute(string name, object? value)
    {
        if (value is not null)
        {
            Html($" {name}=\"{Escape(value is bool flag ? flag ? "true" : "false" : ToText(value))}\"");
        }
    }

    /// <summary>Writes an attribute that is either there or not.</summary>
    public void Flag(string name, object? value)
    {
        if (value is not (null or false or "" or 0))
        {
            Html($" {name}");
        }
    }

    /// <summary>Writes a class attribute with the names that apply.</summary>
    public void Classes(params object?[] names) =>
        Attribute("class", string.Join(' ', names.Where(n => n is not (null or "")).Select(n => ToText(n!))));

    /// <summary>Writes a value as HTML, or as the content of a script or style element.</summary>
    public void Raw(object? value) => Html(value is null or bool ? "" : ToText(value));

    internal static string Escape(string text) =>
        text.AsSpan().IndexOfAny("&<\"") < 0 ? text : text.Replace("&", "&amp;").Replace("<", "&lt;").Replace("\"", "&quot;");

    private void Content(object? value)
    {
        switch (value)
        {
            case null or bool:
                break;
            case Server.Markup markup:
                markup.Write(this);
                break;
            case Server.List list:
                foreach (var row in list.Rows())
                {
                    Row(Resolve(row));
                }

                break;
            case Server.Title title:
                WriteTitle(title);
                break;
            default:
                Html(Escape(ToText(value)));
                break;
        }
    }

    private void Row(object? row)
    {
        var marks = row is not Server.Markup { IsElement: true };
        Start(marks);
        Content(row);
        End(marks);
    }

    private void WriteTitle(Server.Title title)
    {
        var start = _html.Length;
        _inTitle = true;
        Content(Resolve(title.Children));
        _inTitle = false;
        Title = $"<title>{_html.ToString(start, _html.Length - start)}</title>";
        _html.Length = start;
    }

    private void Start(bool marks) => Html(marks && !_inTitle ? "<!--$-->" : "");

    private void End(bool marks) => Html(marks && !_inTitle ? "<!--/-->" : "");

    private static object? Resolve(object? value)
    {
        while (value is Server.Component component)
        {
            value = component.Render();
        }

        return value;
    }

    /// <summary>The text that JavaScript makes of the same value.</summary>
    private static string ToText(object value) => value switch
    {
        string text => text,
        char character => character.ToString(),
        Enum when value.GetType().GetCustomAttribute<StringEnumAttribute>() is not null => value.ToString()!,
        Enum => Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
        sbyte or byte or short or ushort or int or uint or long or ulong =>
            ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture),
        double or float when Math.Abs(Convert.ToDouble(value)) is 0 or (>= 1e-4 and < 1e15) =>
            ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture),
        _ => throw new NotSupportedException($"A {value.GetType().Name} looks different in .NET and in JavaScript. Make it a string first."),
    };
}
