using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Browser.Tests;

/// <summary>Tests the headless components on the sample apps' page with all of them. They must be the same in each app.</summary>
public sealed class HeadlessTests(BrowserFixture fixture)
{
    public static TheoryData<string> Apps => ["React", "Solid", "Glimt"];

    [Fact]
    public async Task The_servers_write_the_same_attributes()
    {
        await using var context = await fixture.Browser.NewContextAsync();
        var page = await context.NewPageAsync();
        var pages = new Dictionary<string, string>();
        foreach (var app in Apps)
        {
            var html = await (await context.APIRequest.GetAsync($"{fixture.Apps[app]}components")).TextAsync();
            // Every id is replaced by its number on the page, since each framework makes its own.
            pages[app] = await page.EvaluateAsync<string>("""
                html => {
                  const root = new DOMParser().parseFromString(html, 'text/html').querySelector('#root')
                  const ids = [...root.querySelectorAll('[id]')].map(e => e.id)
                  const number = value => value.split(' ').map(id => ids.indexOf(id)).join(' ')
                  const isId = name => ['id', 'for', 'popovertarget', 'aria-controls', 'aria-labelledby', 'aria-describedby'].includes(name)
                  return [...root.querySelectorAll('*')].map(e => {
                    const attributes = [...e.attributes].filter(a => a.name !== 'data-hk')
                      .map(a => `${a.name}="${isId(a.name) ? number(a.value) : a.value}"`).sort()
                    return `${[e.localName, ...attributes].join(' ')}: ${e.children.length ? '' : e.textContent}`
                  }).join('\n')
                }
                """, html);
        }

        Assert.Contains("aria-haspopup=\"menu\"", pages["React"]);
        Assert.Equal(pages["React"], pages["Solid"]);
        Assert.Equal(pages["React"], pages["Glimt"]);
        // Everything that a part refers to is on the page.
        Assert.DoesNotContain("\"-1\" ", pages["React"].Replace("tabindex=\"-1\"", ""));
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_menu_is_used_with_the_keyboard(string app)
    {
        await using var visit = await Open(app);
        var button = visit.Button("Mer");
        await Expect(button).ToHaveAttributeAsync("aria-expanded", "false");

        await button.PressAsync("ArrowDown");
        await Expect(visit.Item("Kopiera")).ToBeFocusedAsync();
        await Expect(button).ToHaveAttributeAsync("aria-expanded", "true");

        // The third can't be chosen.
        await visit.Press("ArrowDown", "ArrowDown");
        await Expect(visit.Item("Ta bort")).ToBeFocusedAsync();
        await visit.Press("ArrowDown");
        await Expect(visit.Item("Kopiera")).ToBeFocusedAsync();
        await visit.Press("End");
        await Expect(visit.Item("Ta bort")).ToBeFocusedAsync();

        await visit.Press("s", "k");
        await Expect(visit.Item("Skriv ut")).ToBeFocusedAsync();
        await visit.Press("Enter");
        await Expect(visit.Page.GetByRole(AriaRole.Status)).ToHaveTextAsync("Utskriven");
        await Expect(visit.Item("Kopiera")).ToBeHiddenAsync();
        await Expect(button).ToBeFocusedAsync();
        await Expect(button).ToHaveAttributeAsync("aria-expanded", "false");

        await visit.Press("ArrowUp");
        await Expect(visit.Item("Ta bort")).ToBeFocusedAsync();
        await visit.Press("Escape");
        await Expect(visit.Item("Kopiera")).ToBeHiddenAsync();
        await Expect(button).ToBeFocusedAsync();

        await visit.Press("Space");
        await Expect(visit.Item("Kopiera")).ToBeFocusedAsync();
        await visit.Press("Space");
        await Expect(visit.Page.GetByRole(AriaRole.Status)).ToHaveTextAsync("Kopierad");
        await Expect(visit.Item("Kopiera")).ToBeHiddenAsync();

        await visit.Press("ArrowDown", "Tab");
        await Expect(visit.Item("Kopiera")).ToBeHiddenAsync();
        await Expect(visit.Button("Ny kund")).ToBeFocusedAsync();
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_menu_is_used_with_the_mouse(string app)
    {
        await using var visit = await Open(app);
        var button = visit.Button("Mer");

        await button.ClickAsync();
        await visit.Item("Skriv ut").HoverAsync();
        await Expect(visit.Item("Skriv ut")).ToBeFocusedAsync();
        await button.ClickAsync();
        await Expect(visit.Item("Skriv ut")).ToBeHiddenAsync();
        await Expect(button).ToHaveAttributeAsync("aria-expanded", "false");

        await button.ClickAsync();
        await Expect(visit.Item("Skriv ut")).ToBeVisibleAsync();
        await visit.Page.Mouse.ClickAsync(1000, 5);
        await Expect(visit.Item("Skriv ut")).ToBeHiddenAsync();
        await Expect(button).ToHaveAttributeAsync("aria-expanded", "false");

        await button.ClickAsync();
        await visit.Item("Arkivera").ClickAsync(new() { Force = true });
        await Expect(visit.Item("Arkivera")).ToBeVisibleAsync();
        await visit.Item("Kopiera").ClickAsync();
        await Expect(visit.Page.GetByRole(AriaRole.Status)).ToHaveTextAsync("Kopierad");
        await Expect(visit.Item("Arkivera")).ToBeHiddenAsync();
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_menu_can_open_a_dialog_that_must_be_answered(string app)
    {
        await using var visit = await Open(app);
        var dialog = visit.Page.GetByRole(AriaRole.Alertdialog, new() { Name = "Ta bort ordern?" });
        await visit.Button("Mer").PressAsync("ArrowUp");
        await visit.Press("Enter");
        await Expect(dialog).ToBeVisibleAsync();
        await Expect(dialog).ToHaveAccessibleDescriptionAsync("Det går inte att ångra.");
        await Expect(visit.Item("Ta bort")).ToBeHiddenAsync();
        await Expect(visit.Button("Avbryt")).ToBeFocusedAsync();

        await visit.Page.Mouse.ClickAsync(5, 5);
        await Expect(dialog).ToBeVisibleAsync();
        await visit.Press("Escape");
        await Expect(dialog).ToBeHiddenAsync();
        await Expect(visit.Button("Mer")).ToBeFocusedAsync();

        await visit.Press("ArrowUp", "Enter");
        await visit.Button("Ja, ta bort").ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();
        await Expect(visit.Page.GetByRole(AriaRole.Status)).ToHaveTextAsync("Borttagen");
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_dialog_closes_in_every_way_and_gives_the_focus_back(string app)
    {
        await using var visit = await Open(app);
        var dialog = visit.Page.GetByRole(AriaRole.Dialog, new() { Name = "Ny kund" });
        Func<Task>[] ways =
        [
            () => visit.Press("Escape"),
            () => visit.Page.Mouse.ClickAsync(5, 5),
            () => visit.Button("Stäng").ClickAsync(),
        ];
        foreach (var close in ways)
        {
            await visit.Button("Ny kund").ClickAsync();
            await Expect(dialog).ToBeVisibleAsync();
            await Expect(dialog.GetByLabel("Namn")).ToBeFocusedAsync();
            await dialog.GetByLabel("Namn").FillAsync("Anna");
            await dialog.ClickAsync(new() { Position = new() { X = 3, Y = 3 } });
            await Expect(dialog).ToBeVisibleAsync();

            await close();
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(visit.Button("Ny kund")).ToBeFocusedAsync();
        }
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_popover_stays_open_while_it_is_used(string app)
    {
        await using var visit = await Open(app);
        var field = visit.Page.GetByLabel("Bara obetalda");
        await visit.Button("Filter").ClickAsync();
        await field.CheckAsync();
        await Expect(visit.Button("Filter")).ToHaveAttributeAsync("aria-expanded", "true");

        await visit.Press("Escape");
        await Expect(field).ToBeHiddenAsync();
        await Expect(visit.Button("Filter")).ToBeFocusedAsync();
        await Expect(visit.Button("Filter")).ToHaveAttributeAsync("aria-expanded", "false");
        await visit.Press("Enter");
        await Expect(field).ToBeCheckedAsync();
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_popover_is_beside_its_button(string app)
    {
        await using var visit = await Open(app);
        await visit.Button("Filter").ClickAsync();

        var button = (await visit.Button("Filter").BoundingBoxAsync())!;
        var panel = (await visit.Page.Locator("[popover]:popover-open").BoundingBoxAsync())!;
        Assert.Equal(button.X, panel.X, 1f);
        Assert.InRange(panel.Y - (button.Y + button.Height), 0, 10);
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_listbox_has_a_value(string app)
    {
        await using var visit = await Open(app);
        var button = visit.Button("Status Alla");
        await visit.Page.GetByText("Status", new() { Exact = true }).ClickAsync();
        await Expect(visit.Page.GetByRole(AriaRole.Listbox, new() { Name = "Status" })).ToBeVisibleAsync();
        await Expect(visit.Option("Alla")).ToBeFocusedAsync();
        await Expect(visit.Option("Alla")).ToHaveAttributeAsync("aria-selected", "true");
        await visit.Option("Nya").ClickAsync();
        await Expect(visit.Option("Nya")).ToBeHiddenAsync();

        button = visit.Button("Status Nya");
        await Expect(button).ToBeFocusedAsync();
        await visit.Press("ArrowDown");
        await Expect(visit.Option("Nya")).ToBeFocusedAsync();
        await visit.Press("s", "Space");
        await Expect(visit.Button("Status Skickade")).ToBeFocusedAsync();
        await visit.Press("ArrowUp");
        await Expect(visit.Option("Skickade")).ToBeFocusedAsync();
        await Expect(visit.Option("Skickade")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(visit.Option("Nya")).ToHaveAttributeAsync("aria-selected", "false");
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_combobox_searches_and_chooses(string app)
    {
        await using var visit = await Open(app);
        var field = visit.Page.GetByRole(AriaRole.Combobox, new() { Name = "Kund" });
        var active = visit.Page.Locator("[role=option][data-active]");
        await Expect(field).ToHaveValueAsync("Fjäll & Friluft");
        await Expect(field).ToHaveAttributeAsync("aria-expanded", "false");

        await field.SelectTextAsync();
        await visit.Press("N", "O", "R", "R");
        await Expect(visit.Page.GetByRole(AriaRole.Option)).ToHaveCountAsync(2);
        await Expect(active).ToHaveTextAsync("Norrlands Trä, Sundsvall");
        await visit.Press("ArrowDown");
        await Expect(active).ToHaveTextAsync("Norrskenets Café, Kiruna");
        Assert.Equal(await active.GetAttributeAsync("id"), await field.GetAttributeAsync("aria-activedescendant"));
        await Expect(field).ToBeFocusedAsync();
        await visit.Press("Enter");
        await Expect(field).ToHaveValueAsync("Norrskenets Café");
        await Expect(field).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(visit.Page.GetByText("Vald: k6")).ToBeVisibleAsync();
        await Expect(visit.Page.GetByRole(AriaRole.Option)).ToHaveCountAsync(0);

        // All are there when nothing is written, and the search starts at the chosen one.
        await visit.Press("ArrowDown");
        await Expect(visit.Page.GetByRole(AriaRole.Option)).ToHaveCountAsync(8);
        await Expect(active).ToHaveTextAsync("Norrskenets Café, Kiruna");
        await visit.Press("Escape");
        await Expect(field).ToHaveAttributeAsync("aria-expanded", "false");

        // What isn't a choice doesn't stay.
        await field.FillAsync("xyz");
        await Expect(visit.Page.GetByText("Ingen kund heter så")).ToBeVisibleAsync();
        await visit.Press("Enter", "Tab");
        await Expect(field).ToHaveValueAsync("Norrskenets Café");
        await Expect(visit.Page.GetByText("Ingen kund heter så")).ToBeHiddenAsync();

        await field.FillAsync("");
        await Expect(visit.Page.GetByText("Vald: ingen")).ToBeVisibleAsync();
        await Expect(active).ToHaveCountAsync(0);
        await visit.Press("ArrowUp");
        await Expect(active).ToHaveTextAsync("Östersunds Cykel, Östersund");
        await visit.Press("Escape");
        await Expect(field).ToHaveValueAsync("");
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_combobox_is_used_with_the_mouse(string app)
    {
        await using var visit = await Open(app);
        var field = visit.Page.GetByRole(AriaRole.Combobox, new() { Name = "Kund" });
        await visit.Button("Visa alla kunder").ClickAsync();
        await Expect(field).ToBeFocusedAsync();
        await Expect(visit.Page.GetByRole(AriaRole.Option)).ToHaveCountAsync(8);

        await visit.Option("Boda Bygg, Umeå").ClickAsync(new() { Force = true });
        await Expect(visit.Page.GetByText("Vald: k3")).ToBeVisibleAsync();
        await visit.Option("Gävle Glas, Gävle").ClickAsync();
        await Expect(field).ToHaveValueAsync("Gävle Glas");
        await Expect(field).ToBeFocusedAsync();
        await Expect(visit.Page.GetByRole(AriaRole.Option)).ToHaveCountAsync(0);

        await visit.Button("Visa alla kunder").ClickAsync();
        await visit.Button("Visa alla kunder").ClickAsync();
        await Expect(visit.Page.GetByRole(AriaRole.Option)).ToHaveCountAsync(0);
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task Tabs_follow_the_arrow_keys(string app)
    {
        await using var visit = await Open(app);
        ILocator Tab(string name) => visit.Page.GetByRole(AriaRole.Tab, new() { Name = name });
        await Expect(visit.Page.GetByRole(AriaRole.Tabpanel, new() { Name = "Leverans" })).ToHaveTextAsync("Skickas i morgon");

        await Tab("Betalning").ClickAsync();
        await Expect(visit.Page.GetByRole(AriaRole.Tabpanel)).ToHaveTextAsync("Faktura, 30 dagar");
        await visit.Press("ArrowRight");
        await Expect(Tab("Historik")).ToBeFocusedAsync();
        await Expect(Tab("Historik")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(visit.Page.GetByRole(AriaRole.Tabpanel)).ToHaveTextAsync("Lagd i går");
        await visit.Press("ArrowRight");
        await Expect(Tab("Leverans")).ToBeFocusedAsync();

        // Only the chosen one is reached with Tab.
        await visit.Press("Tab");
        await Expect(visit.Page.GetByRole(AriaRole.Tabpanel)).ToBeFocusedAsync();
        await visit.Press("Shift+Tab");
        await Expect(Tab("Leverans")).ToBeFocusedAsync();

        await visit.Page.EvaluateAsync("document.documentElement.dir = 'rtl'");
        await visit.Press("ArrowLeft");
        await Expect(Tab("Betalning")).ToBeFocusedAsync();
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_tooltip_is_shown_for_the_pointer_and_for_the_keyboard(string app)
    {
        await using var visit = await Open(app);
        var tip = visit.Page.GetByRole(AriaRole.Tooltip);
        await Expect(visit.Button("?")).ToHaveAccessibleDescriptionAsync("Visar bara vissa ordrar");
        await visit.Button("?").HoverAsync();
        await Expect(tip).ToBeVisibleAsync();
        await tip.HoverAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);
        await Expect(tip).ToBeVisibleAsync();
        await visit.Page.Mouse.MoveAsync(1000, 5);
        await Expect(tip).ToBeHiddenAsync();

        await visit.Button("Filter").FocusAsync();
        await visit.Press("Tab");
        await Expect(tip).ToBeVisibleAsync();
        await visit.Press("Escape");
        await Expect(tip).ToBeHiddenAsync();
        await Expect(visit.Button("?")).ToBeFocusedAsync();
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_disclosure_shows_what_comes_after_it(string app)
    {
        await using var visit = await Open(app);
        var terms = visit.Page.GetByText("Öppet köp i 30 dagar.");
        await Expect(terms).ToBeHiddenAsync();
        await visit.Button("Visa villkor").ClickAsync();
        await Expect(terms).ToBeVisibleAsync();
        await Expect(visit.Button("Dölj villkor")).ToHaveAttributeAsync("aria-expanded", "true");
        await visit.Button("Dölj villkor").ClickAsync();
        await Expect(terms).ToBeHiddenAsync();
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_menu_opens_before_the_page_is_taken_over(string app)
    {
        var ready = new TaskCompletionSource();
        await using var visit = await Open(app, async route =>
        {
            await ready.Task;
            await route.ContinueAsync();
        });
        await visit.Button("Mer").ClickAsync();
        await Expect(visit.Item("Kopiera")).ToBeVisibleAsync();

        ready.SetResult();
        await Expect(visit.Button("Mer")).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(visit.Item("Kopiera")).ToBeFocusedAsync();
        await visit.Press("Escape");
        await Expect(visit.Item("Kopiera")).ToBeHiddenAsync();
        await Expect(visit.Button("Mer")).ToHaveAttributeAsync("aria-expanded", "false");
    }

    private async Task<Visit> Open(string app, Func<IRoute, Task>? scripts = null)
    {
        var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps[app] });
        var page = await context.NewPageAsync();
        context.SetDefaultTimeout(5000);
        var visit = new Visit(context, page);
        page.PageError += (_, error) => visit.Problems.Add(error);
        page.Console += (_, message) =>
        {
            if (message.Type is "error" or "warning" && !message.Location.EndsWith("/favicon.ico:0:0"))
            {
                visit.Problems.Add(message.Text);
            }
        };
        if (scripts is not null)
        {
            await page.RouteAsync("**/*.js", scripts);
            await page.GotoAsync("/components", new() { WaitUntil = WaitUntilState.Commit });
            return visit;
        }

        await page.GotoAsync("/components");
        // React takes over the page in steps.
        await page.WaitForFunctionAsync(
            "isReact => !isReact || Object.keys(document.querySelector('main')).some(k => k.startsWith('__reactProps'))", app == "React");
        return visit;
    }

    private sealed class Visit(IBrowserContext context, IPage page) : IAsyncDisposable
    {
        public IPage Page => page;

        public List<string> Problems { get; } = [];

        public ILocator Button(string name) => page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

        public ILocator Item(string name) => page.GetByRole(AriaRole.Menuitem, new() { Name = name });

        public ILocator Option(string name) => page.GetByRole(AriaRole.Option, new() { Name = name });

        public async Task Press(params string[] keys)
        {
            foreach (var key in keys)
            {
                await page.Keyboard.PressAsync(key);
                // The browser tells the page a moment later that it has closed something. Nobody presses keys that fast.
                await page.EvaluateAsync("() => new Promise(done => setTimeout(done))");
            }
        }

        public async ValueTask DisposeAsync()
        {
            await context.DisposeAsync();
            Assert.Empty(Problems);
        }
    }
}
