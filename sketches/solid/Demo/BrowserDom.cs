using System.Runtime.InteropServices.JavaScript;

namespace Demo;

/// <summary>Sends each change to the few functions in dom.js.</summary>
public sealed partial class BrowserDom : IDom
{
    private static readonly Dictionary<int, Action<DomEvent>> Handlers = [];
    private readonly HashSet<int> _defined = [];
    private int _lastId;

    public static Task LoadAsync() => JSHost.ImportAsync("dom", "../dom.js");

    public static void Show(Func<View> component, string selector) =>
        AppendTo(selector, Renderer.Mount(new BrowserDom(), component));

    public int Create(Template template)
    {
        if (_defined.Add(template.Id))
        {
            Define(template.Id, template.Html, template.Holes.Length);
        }

        var id = _lastId + 1;
        _lastId += 1 + template.Holes.Length;
        Create(template.Id, id);
        return id;
    }

    public void SetText(int hole, string text) => Text(hole, text);

    public void SetAttribute(int hole, string name, string? value) => Attribute(hole, name, value);

    public void Listen(int hole, string name, Action<DomEvent> handler)
    {
        Handlers[hole] = handler;
        Reactive.OnCleanup(() => Handlers.Remove(hole));
        Listen(hole, name);
    }

    public void Insert(int hole, int view, int? before) => Insert(hole, view, before ?? 0);

    public void Remove(int view) => RemoveView(view);

    [JSExport]
    internal static void Dispatch(int hole, string value)
    {
        if (Handlers.TryGetValue(hole, out var handler))
        {
            handler(new(value));
        }
    }

    [JSImport("define", "dom")] private static partial void Define(int template, string html, int holes);
    [JSImport("create", "dom")] private static partial void Create(int template, int id);
    [JSImport("text", "dom")] private static partial void Text(int hole, string text);
    [JSImport("attribute", "dom")] private static partial void Attribute(int hole, string name, string? value);
    [JSImport("listen", "dom")] private static partial void Listen(int hole, string name);
    [JSImport("insert", "dom")] private static partial void Insert(int hole, int view, int before);
    [JSImport("remove", "dom")] private static partial void RemoveView(int view);
    [JSImport("appendTo", "dom")] private static partial void AppendTo(string selector, int view);
}
