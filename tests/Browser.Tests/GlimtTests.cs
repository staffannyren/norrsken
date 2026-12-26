using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Browser.Tests;

/// <summary>Tests what Glimt does in the browser, with the pages in Glimt.App.</summary>
public sealed class GlimtTests(BrowserFixture fixture)
{
    // Attributes in order, and without those that the browser has as properties instead.
    private const string Html = """
        root => {
          const clone = root.cloneNode(true)
          for (const e of clone.querySelectorAll('*')) {
            const attributes = [...e.attributes].sort((a, b) => a.name < b.name ? -1 : 1)
            attributes.forEach(a => e.removeAttribute(a.name))
            attributes.filter(a => !['value', 'checked', 'selected'].includes(a.name)).forEach(a => e.setAttribute(a.name, a.value))
          }
          clone.querySelectorAll('textarea').forEach(e => { e.textContent = '' })
          return clone.innerHTML
        }
        """;

    [Theory]
    [InlineData("Cases", "/cases")]
    [InlineData("Cases", "/table?rows=30")]
    [InlineData("Cases", "/changes")]
    [InlineData("Cases", "/waiting")]
    [InlineData("Glimt", "/components")]
    public async Task The_browser_makes_the_same_page_as_the_server(string app, string url)
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps[app] });
        var server = await context.NewPageAsync();
        await server.RouteAsync("**/*.js", route => route.AbortAsync());
        await server.GotoAsync(url);
        var expected = await server.Locator("#root").EvaluateAsync<string>(Html);

        // Without anything to take over, the browser makes all of it.
        var browser = await context.NewPageAsync();
        await browser.RouteAsync(u => new Uri(u).AbsolutePath == url.Split('?')[0], async route =>
        {
            var html = await (await route.FetchAsync()).TextAsync();
            var start = html.IndexOf("<div id=\"root\">") + "<div id=\"root\">".Length;
            await route.FulfillAsync(new()
            {
                ContentType = "text/html; charset=utf-8",
                Body = html[..start] + html[html.IndexOf("</div><script id=\"norrsken-props\"")..],
            });
        });
        await browser.GotoAsync(url);
        await Assertions.Expect(browser.Locator("#root")).Not.ToBeEmptyAsync();
        // The effects on this page change a text as soon as they run.
        expected = url == "/changes"
            ? expected.Replace("<p id=\"effects\"></p>", "<p id=\"effects\">0+0=0</p>").Replace("<p id=\"shown\"></p>", "<p id=\"shown\">0: even</p>")
            : expected;
        Assert.Equal(expected, await browser.Locator("#root").EvaluateAsync<string>(Html));

        var (page, problems) = await Open(context, url);
        Assert.Equal(expected, await page.Locator("#root").EvaluateAsync<string>(Html));
        Assert.True(await page.EvaluateAsync<bool>("[...document.querySelectorAll('#root *')].every(e => e.fromServer)"));
        Assert.Empty(problems);
    }

    [Fact]
    public async Task Events_and_classes_work_after_the_page_is_taken_over()
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps["Cases"] });
        var (page, problems) = await Open(context, "/cases");

        await page.GetByRole(AriaRole.Button).ClickAsync();

        await Assertions.Expect(page.GetByRole(AriaRole.Button)).ToHaveTextAsync("Clicked 1 times");
        await Assertions.Expect(page.GetByText("classes")).ToHaveClassAsync("one $two active a-b");
        Assert.Empty(problems);
    }

    [Fact]
    public async Task An_event_can_wait_and_show_that_it_does()
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps["Cases"] });
        var (page, _) = await Open(context, "/waiting");
        var answer = new TaskCompletionSource();
        await page.RouteAsync("**/search?*", async route =>
        {
            await answer.Task;
            await route.ContinueAsync();
        });
        var button = page.GetByRole(AriaRole.Button, new() { Name = "Good" });

        await button.ClickAsync();
        await Assertions.Expect(page.Locator("#busy")).ToHaveTextAsync("Searching");
        await Assertions.Expect(button).ToBeDisabledAsync();
        answer.SetResult();

        await Assertions.Expect(page.Locator("#found")).ToHaveTextAsync("Found one");
        await Assertions.Expect(page.Locator("#busy")).ToHaveTextAsync("Ready");
        await page.GetByRole(AriaRole.Button, new() { Name = "Bad" }).ClickAsync();
        await Assertions.Expect(page.Locator("#error")).ToHaveTextAsync("Status 500");
        await Assertions.Expect(page.Locator("#found")).ToHaveTextAsync("None");
        await Assertions.Expect(button).ToBeEnabledAsync();
    }

    [Fact]
    public async Task An_old_answer_can_be_ignored_and_a_field_read_after_waiting()
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps["Cases"] });
        var (page, problems) = await Open(context, "/waiting");
        var (first, isAnswered) = (new TaskCompletionSource(), new TaskCompletionSource());
        await page.RouteAsync("**/search?text=a", async route =>
        {
            await first.Task;
            await route.ContinueAsync();
        });
        page.Response += (_, response) =>
        {
            if (response.Url.EndsWith("text=a"))
            {
                isAnswered.SetResult();
            }
        };

        await page.GetByLabel("Typed").FillAsync("a");
        await page.GetByLabel("Typed").FillAsync("ab");
        await Assertions.Expect(page.Locator("#newest")).ToHaveTextAsync("Found ab");
        first.SetResult();
        await isAnswered.Task;
        await page.EvaluateAsync("() => new Promise(done => setTimeout(done, 100))");

        await Assertions.Expect(page.Locator("#newest")).ToHaveTextAsync("Found ab");
        await Assertions.Expect(page.Locator("#delayed")).ToHaveTextAsync("ab");
        Assert.Empty(problems);
    }

    [Fact]
    public async Task Rows_that_are_still_there_are_kept_in_any_order()
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps["Cases"] });
        var (page, problems) = await Open(context, "/changes");

        // Goes through random lists, some with the same item twice, and tells what went wrong.
        var wrong = await page.EvaluateAsync<string?>("""
            () => {
              let seed = 1
              const random = n => (seed = (seed * 16807) % 2147483647) % n
              const input = document.querySelector('#items')
              const rows = () => [...document.querySelectorAll('ul li')]
              let before = rows()
              let removed = 0
              for (let round = 0; round < 500; round++) {
                const items = Array.from({ length: random(12) }, () => 'abcdefghijklmnop'[random(16)])
                input.value = items.join(',')
                input.dispatchEvent(new Event('input'))
                const after = rows()
                if (after.map(r => r.textContent).join() !== items.join()) return `${round}: ${items} became ${after.map(r => r.textContent)}`
                const mixed = document.querySelector('#mixed').textContent
                if (mixed !== items.map(i => i + ';').join('')) return `${round}: ${items} became ${mixed}`
                for (const item of new Set(items)) {
                  const count = list => list.filter(r => r.textContent === item).length
                  const kept = after.filter(r => r.textContent === item && before.includes(r)).length
                  if (kept !== Math.min(count(before), count(after))) return `${round}: ${item} was made again`
                }
                removed += before.filter(r => !after.includes(r)).length
                if (document.querySelector('#removed').textContent !== String(removed)) return `${round}: cleanups`
                before = after
              }
              return null
            }
            """);

        Assert.Null(wrong);
        Assert.Empty(problems);
    }

    [Fact]
    public async Task A_moved_field_keeps_its_text_and_focus()
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps["Cases"] });
        var (page, _) = await Open(context, "/changes");
        await page.GetByLabel("a", new() { Exact = true }).FillAsync("written");

        await page.EvaluateAsync("""
            () => { const i = document.querySelector('#items'); i.value = 'c,b,a,d'; i.dispatchEvent(new Event('input')) }
            """);

        await Assertions.Expect(page.GetByLabel("a", new() { Exact = true })).ToBeFocusedAsync();
        await Assertions.Expect(page.GetByLabel("a", new() { Exact = true })).ToHaveValueAsync("written");
    }

    [Fact]
    public async Task A_choice_is_only_made_again_when_its_condition_changes()
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps["Cases"] });
        var (page, problems) = await Open(context, "/changes");
        var count = page.GetByRole(AriaRole.Button, new() { Name = "Count" });
        await page.Locator("#kept").FillAsync("written");

        await count.ClickAsync();
        await Assertions.Expect(page.Locator("#few")).ToHaveTextAsync("Few: 1 ");
        await Assertions.Expect(page.Locator("#kept")).ToHaveValueAsync("written");
        await Assertions.Expect(page.Locator("#text b")).ToHaveTextAsync("odd");
        await Assertions.Expect(page.Locator("#effects")).ToHaveTextAsync("1+1=2");
        // An effect sees the page as it is after the change.
        await Assertions.Expect(page.Locator("#shown")).ToHaveTextAsync("1: odd");
        await Assertions.Expect(page).ToHaveTitleAsync("Count 1");

        await count.ClickAsync();
        await Assertions.Expect(page.Locator("#some")).ToHaveTextAsync("Some: 2");
        await Assertions.Expect(page.Locator("#few")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#text")).ToHaveTextAsync("even");
        await count.ClickAsync();
        await count.ClickAsync();
        await Assertions.Expect(page.Locator("#many")).ToBeVisibleAsync();

        await page.GetByRole(AriaRole.Button, new() { Name = "Reset" }).ClickAsync();
        await Assertions.Expect(page.Locator("#few")).ToHaveTextAsync("Few: 0 ");
        await Assertions.Expect(page.Locator("#area")).ToHaveValueAsync("x");
        await Assertions.Expect(page.Locator("#choice")).ToHaveValueAsync("x");
        Assert.Empty(problems);
    }

    [Fact]
    public async Task Rows_that_the_browser_makes_are_like_those_from_the_server()
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps["Glimt"] });
        var (page, problems) = await Open(context, "/orders");
        var expected = await Table();

        await page.GetByLabel("Sök kund").FillAsync("nobody");
        await Assertions.Expect(page.GetByRole(AriaRole.Row)).ToHaveCountAsync(1);
        await page.GetByLabel("Sök kund").FillAsync("");
        await Assertions.Expect(page.GetByRole(AriaRole.Row)).ToHaveCountAsync(5);

        Assert.Contains("15 december 2026", expected);
        Assert.Contains("1250,50", expected);
        Assert.Equal(expected, await Table());
        Assert.Empty(problems);

        // New rows have new ids.
        async Task<string> Table() => Regex.Replace(await page.GetByRole(AriaRole.Table).InnerHTMLAsync(), " id=\"g\\d+", " id=\"");
    }

    [Fact]
    public async Task What_is_typed_before_the_page_is_ready_is_not_lost()
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps["Cases"] });
        var page = await context.NewPageAsync();
        var typed = new TaskCompletionSource();
        await page.RouteAsync("**/*.js", async route =>
        {
            await typed.Task;
            await route.ContinueAsync();
        });
        await page.GotoAsync("/changes", new() { WaitUntil = WaitUntilState.Commit });
        await page.Locator("#items").FillAsync("early");
        typed.SetResult();

        await Assertions.Expect(page.GetByRole(AriaRole.Listitem)).ToHaveCountAsync(1);
        await Assertions.Expect(page.GetByRole(AriaRole.Listitem)).ToHaveTextAsync("early");
        await Assertions.Expect(page.Locator("#items")).ToHaveValueAsync("early");
    }

    [Fact]
    public async Task What_is_clicked_before_the_page_is_ready_is_not_lost()
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps["Cases"] });
        var page = await context.NewPageAsync();
        var clicked = new TaskCompletionSource();
        await page.RouteAsync("**/*.js", async route =>
        {
            await clicked.Task;
            await route.ContinueAsync();
        });
        await page.GotoAsync("/changes", new() { WaitUntil = WaitUntilState.Commit });
        var count = page.GetByRole(AriaRole.Button, new() { Name = "Count" });
        await count.ClickAsync();
        await count.ClickAsync();
        clicked.SetResult();

        await Assertions.Expect(page.Locator("#some")).ToHaveTextAsync("Some: 2");
        await count.ClickAsync();
        await Assertions.Expect(page.Locator("#some")).ToHaveTextAsync("Some: 3");
    }

    private static async Task<(IPage, List<string>)> Open(IBrowserContext context, string url)
    {
        var page = await context.NewPageAsync();
        var problems = new List<string>();
        page.PageError += (_, error) => problems.Add(error);
        page.Console += (_, message) =>
        {
            if (message.Type is "error" or "warning" && !message.Location.EndsWith("/favicon.ico:0:0"))
            {
                problems.Add(message.Text);
            }
        };
        // Runs before the page's own script, which waits for the whole document.
        await page.AddInitScriptAsync("""
            document.addEventListener('readystatechange', () =>
              document.readyState === 'interactive' && document.querySelectorAll('#root *').forEach(e => { e.fromServer = true }))
            """);
        await page.GotoAsync(url);
        return (page, problems);
    }
}
