namespace Tests;

public class ViewTests
{
    [Fact]
    public void A_change_touches_only_the_hole_that_reads_the_signal()
    {
        var count = Signal(1);
        var name = Signal("Ada");
        var runs = 0;
        var dom = new LogDom();
        Renderer.Mount(dom, () =>
        {
            runs++;
            return Html($"<p>{count}</p><p title={name}>{() => name.Value.Length}</p>");
        });
        dom.Log.Clear();

        count.Value = 2;

        Assert.Equal(["text 2=2"], dom.Log);
        Assert.Equal(1, runs);
    }

    [Fact]
    public void A_list_keeps_the_rows_that_are_still_there()
    {
        var items = Signal<string[]>(["a", "b", "c"]);
        var rendered = new List<string>();
        var dom = new LogDom();
        Renderer.Mount(dom, () => Html($"""<ul>{For(() => items.Value, item =>
        {
            rendered.Add(item);
            return Html($"<li>{item}</li>");
        })}</ul>"""));
        rendered.Clear();
        dom.Log.Clear();

        items.Value = ["a", "c", "d"];

        Assert.Equal(["d"], rendered);
        Assert.Single(dom.Log, l => l.StartsWith("remove"));
        Assert.Single(dom.Log, l => l.StartsWith("insert"));
    }

    [Fact]
    public void A_removed_view_stops_listening()
    {
        var show = Signal(true);
        var count = Signal(1);
        var dom = new LogDom();
        Renderer.Mount(dom, () => Html($"{(() => show.Value ? Html($"<b>{count}</b>") : null)}"));
        show.Value = false;
        dom.Log.Clear();

        count.Value = 2;

        Assert.Empty(dom.Log);
    }

    [Fact]
    public void Renders_to_encoded_HTML_on_the_server()
    {
        var name = Signal("<script>\"");
        var view = Html($"""
            <p title={name} hidden={false} onclick={() => name.Value = ""}>{name}</p>{For(() => new[] { 1, 2 }, i => Html($"<i>{i}</i>"))}
            """);

        Assert.Equal(
            "<p title=\"&lt;script&gt;&quot;\"  >&lt;script&gt;&quot;</p><i>1</i><i>2</i>",
            view.ToHtml());
    }

    [Fact]
    public void A_hole_must_be_a_whole_attribute() =>
        Assert.Throws<FormatException>(() => Html($"""<p class="a {"b"}"></p>"""));

    private sealed class LogDom : IDom
    {
        private int _lastId;

        public List<string> Log { get; } = [];

        public int Create(Template template)
        {
            var id = _lastId + 1;
            _lastId += 1 + template.Holes.Length;
            Log.Add($"create {id}");
            return id;
        }

        public void SetText(int hole, string text) => Log.Add($"text {hole}={text}");
        public void SetAttribute(int hole, string name, string? value) => Log.Add($"attribute {hole} {name}={value}");
        public void Listen(int hole, string name, Action<DomEvent> handler) => Log.Add($"listen {hole} {name}");
        public void Insert(int hole, int view, int? before) => Log.Add($"insert {view}");
        public void Remove(int view) => Log.Add($"remove {view}");
    }
}
