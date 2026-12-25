using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text;
using Metano.Annotations;

namespace Norrsken.Glimt;

/// <summary>
/// Renders views to HTML in .NET. What it does is what SolidJS's own server rendering does, since SolidJS takes over the
/// HTML in the browser: solid-js/web/dist/server.js and @solidjs/meta. The generated code calls it.
/// </summary>
[Ignore]
[EditorBrowsable(EditorBrowsableState.Never)]
public static class Server
{
    // From generateHydrationScript() in SolidJS 1.9. It keeps clicks and input until the page is taken over.
    private const string HydrationScript =
        """<script>window._$HY||(e=>{let t=e=>e&&e.hasAttribute&&(e.hasAttribute("data-hk")?e:t(e.host&&e.host.nodeType?e.host:e.parentNode));["click", "input"].forEach((o=>document.addEventListener(o,(o=>{if(!e.events)return;let s=t(o.composedPath&&o.composedPath()[0]||o.target);s&&!e.completed.has(s)&&e.events.push([s,o])}))))})(_$HY={events:[],completed:new WeakSet,r:{},fe(){}});</script><!--xs-->""";

    // A page renders on one thread from start to end.
    [ThreadStatic]
    private static Rendering? _current;

    private static Rendering Current =>
        _current ?? throw new InvalidOperationException("A view can only be made while a page is rendered.");

    /// <summary>Renders a page to a whole document.</summary>
    public static string Document(string language, Func<View> page)
    {
        var previous = _current;
        // The page is in three components: MetaProvider, its context and the page itself.
        var rendering = _current = new() { Scope = "000" };
        try
        {
            var body = Content(page());
            var title = rendering.Title is var (id, text) ? $"<title data-sm=\"{id}\">{text}</title>" : "";
            return $"<html lang=\"{Escape(language, '"')}\"><head>{HydrationScript}{title}</head><body><div id=\"root\">{body}</div></body></html>";
        }
        finally
        {
            _current = previous;
        }
    }

    /// <summary>The next number in the current component. The browser counts in the same way.</summary>
    internal static string NextId()
    {
        var count = Current.Count++.ToString(CultureInfo.InvariantCulture);
        // A letter tells how many digits follow, so that 1 and 10 can't be mixed up.
        return Current.Scope + (count.Length > 1 ? (char)('`' + count.Length - 1) : null) + count;
    }

    internal static View Component(Func<View> component)
    {
        var (scope, count) = (NextId(), Current.Count);
        var outer = Current.Scope;
        (Current.Scope, Current.Count) = (scope, 0);
        var view = component();
        (Current.Scope, Current.Count) = (outer, count);
        return view;
    }

    internal static View For<T>(Func<IEnumerable<T>> items, Func<T, View> render) =>
        Component(() => items().Select(render).ToArray() is { Length: > 0 } views ? List(views) : View.Nothing);

    internal static View Title(View children) => Component(() =>
    {
        // The last title on the page is the one that counts.
        Current.Title = (NextId(), Escape(Flatten(children), '<'));
        return null!;
    });

    /// <summary>A view that is ready-made HTML.</summary>
    public static View Html(string html) => new(new View.Html(html));

    /// <summary>A view of a value, or the view itself if it is one.</summary>
    public static View Text(object? value) => value as View ?? (value is null ? null! : new(value));

    /// <summary>Several views after each other.</summary>
    public static View List(params View?[] views) => new(views);

    /// <summary>What is in an element.</summary>
    public static string Content(object? value) => value switch
    {
        null or bool => "",
        View.Html html => html.Text,
        View view => Content(view.Content),
        View?[] views => Join(views),
        _ => Escape(ToText(value), '<'),
    };

    /// <summary>What is in a script or style element.</summary>
    public static string Raw(object? value) => value is null or bool ? "" : ToText(value is View view ? view.Content! : value);

    /// <summary>An attribute, or nothing when the value is null.</summary>
    public static string Attribute(string name, object? value) =>
        value is null ? "" : $" {name}=\"{AttributeText(value)}\"";

    /// <summary>An attribute that is either there or not.</summary>
    public static string Flag(string name, object? value) =>
        value is null or false or "" or 0 ? "" : $" {name}";

    /// <summary>A class attribute with the names that apply.</summary>
    public static string Classes(params object?[] names) =>
        Attribute("class", string.Join(' ', names.Where(n => n is not (null or "")).Select(n => ToText(n!))));

    /// <summary>The value of a style attribute.</summary>
    public static string Style(object? value) => value is null ? "" : AttributeText(value);

    private static string AttributeText(object value) =>
        Escape(value is bool flag ? flag ? "true" : "false" : ToText(value), '"');

    private static string Join(View?[] views)
    {
        var html = new StringBuilder();
        for (var i = 0; i < views.Length; i++)
        {
            // The browser would otherwise see two texts as one.
            if (i > 0 && IsText(views[i - 1]) && IsText(views[i]))
            {
                html.Append("<!--!$-->");
            }

            html.Append(Content(views[i]));
        }

        return html.ToString();
    }

    private static bool IsText(View? view) => view is not (null or { Content: View.Html or View?[] });

    private static string Flatten(View? view) => view?.Content switch
    {
        null => "",
        View?[] views => string.Concat(views.Select(Flatten)),
        View.Html => throw new NotSupportedException("A title can only have text in it."),
        bool flag => flag ? "true" : "false",
        var value => ToText(value),
    };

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

    private static string Escape(string text, char delimiter) =>
        text.Replace("&", "&amp;").Replace(delimiter == '<' ? "<" : "\"", delimiter == '<' ? "&lt;" : "&quot;");

    private sealed class Rendering
    {
        public required string Scope { get; set; }
        public int Count { get; set; }
        public (string Id, string Text)? Title { get; set; }
    }
}
