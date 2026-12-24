namespace Solid;

/// <summary>
/// The document, as seen from C#. A copy of a template gets an id, and its holes get the ids that follow.
/// </summary>
public interface IDom
{
    int Create(Template template);
    void SetText(int hole, string text);
    void SetAttribute(int hole, string name, string? value);
    void Listen(int hole, string name, Action<DomEvent> handler);

    /// <summary>Puts a view last in a hole, or before another view there. Moves it if it is already in the document.</summary>
    void Insert(int hole, int view, int? before);

    void Remove(int view);
}

/// <summary>Connects views to a document. Each hole that can change gets an effect of its own.</summary>
public static class Renderer
{
    /// <summary>Runs the component once and returns its id. Changes after that go straight to the hole they concern.</summary>
    public static int Mount(IDom dom, Func<View> component)
    {
        var id = 0;
        Reactive.Root(() => id = Create(dom, component()));
        return id;
    }

    private static int Create(IDom dom, View view)
    {
        var id = dom.Create(view.Template);
        Reactive.OnCleanup(() => dom.Remove(id));
        for (var i = 0; i < view.Values.Length; i++)
        {
            Connect(dom, id + 1 + i, view.Template.Holes[i], view.Values[i]);
        }

        return id;
    }

    private static void Connect(IDom dom, int id, Hole hole, object? value)
    {
        if (hole.Event is { } name)
        {
            dom.Listen(id, name, e => Reactive.Batch(() => Handle(value, e)));
        }
        else if (value is IList list)
        {
            ConnectList(dom, id, list);
        }
        else if (Content.IsDynamic(value))
        {
            Reactive.Effect(() => Show(dom, id, hole, Content.Read(value)));
        }
        else
        {
            Show(dom, id, hole, value);
        }
    }

    private static void Handle(object? handler, DomEvent e)
    {
        switch (handler)
        {
            case Action action: action(); break;
            case Action<DomEvent> action: action(e); break;
            case Func<object?> function: function(); break;
            default: throw new InvalidOperationException("An event needs a function.");
        }
    }

    private static void Show(IDom dom, int id, Hole hole, object? value)
    {
        if (hole.Attribute is { } attribute)
        {
            dom.SetAttribute(id, attribute, Content.AttributeValue(value));
        }
        else if (value is View view)
        {
            dom.SetText(id, "");
            var child = Create(dom, view);
            dom.Insert(id, child, null);
        }
        else if (value is IList list)
        {
            dom.SetText(id, "");
            ConnectList(dom, id, list);
        }
        else
        {
            dom.SetText(id, Content.Text(value));
        }
    }

    private static void ConnectList(IDom dom, int hole, IList list)
    {
        var order = new List<object>();
        var rows = new Dictionary<object, (int Id, Owner Owner)>();
        Reactive.OnCleanup(() =>
        {
            foreach (var row in rows.Values)
            {
                row.Owner.Dispose();
            }
        });

        Reactive.Effect(() =>
        {
            var items = list.Items().ToList();
            var kept = items.ToHashSet();
            foreach (var gone in order.Where(o => !kept.Contains(o)).ToList())
            {
                rows.Remove(gone, out var row);
                row.Owner.Dispose();
                order.Remove(gone);
            }

            // Backwards, so that the row to stand before is always in place.
            int? before = null;
            for (var i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                if (!rows.TryGetValue(item, out var row))
                {
                    row.Owner = Reactive.Root(() => row.Id = Create(dom, list.Render(item)));
                    rows.Add(item, row);
                    dom.Insert(hole, row.Id, before);
                }
                else if (order.Count == 0 || !order[^1].Equals(item))
                {
                    order.Remove(item);
                    dom.Insert(hole, row.Id, before);
                }
                else
                {
                    order.RemoveAt(order.Count - 1);
                }

                before = row.Id;
            }

            order = items;
        });
    }
}
