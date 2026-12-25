using Microsoft.Playwright;

namespace Browser.Tests;

public sealed class HydrationTests(BrowserFixture fixture) : IClassFixture<BrowserFixture>
{
    [Theory]
    [InlineData("React")]
    [InlineData("Solid")]
    [InlineData("Glimt")]
    public async Task The_browser_takes_over_the_page_without_errors(string app)
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps[app] });
        var page = await context.NewPageAsync();
        var problems = new List<string>();
        page.PageError += (_, error) => problems.Add(error);
        page.Console += (_, message) =>
        {
            // The sample has no icon, which the browser reports as an error.
            if (message.Type is "error" or "warning" && !message.Location.EndsWith("/favicon.ico:0:0"))
            {
                problems.Add(message.Text);
            }
        };

        // Marks elements from the server, to see that the browser keeps them instead of making new ones.
        await page.AddInitScriptAsync("""
            document.addEventListener('DOMContentLoaded', () =>
              document.querySelectorAll('h1, tbody tr').forEach(e => { e.fromServer = true }))
            """);
        await page.GotoAsync("/orders");
        await Assertions.Expect(page.GetByRole(AriaRole.Row)).ToHaveCountAsync(5);

        await page.GetByLabel("Sök kund").FillAsync("öster");

        await Assertions.Expect(page.GetByRole(AriaRole.Row)).ToHaveCountAsync(2);
        await Assertions.Expect(page.GetByText("Visar 1 av 4")).ToBeVisibleAsync();
        Assert.True(await page.EvaluateAsync<bool>(
            "[...document.querySelectorAll('h1, tbody tr')].every(e => e.fromServer)"));
        Assert.Equal(1, await page.Locator("title").CountAsync());
        Assert.Empty(problems);
    }

    [Fact]
    public async Task The_browser_takes_over_a_component_from_npm()
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps["Cases"] });
        var page = await context.NewPageAsync();
        var problems = new List<string>();
        page.PageError += (_, error) => problems.Add(error);

        await page.GotoAsync("/npm");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await Assertions.Expect(page.Locator("svg.lucide-house")).ToHaveCountAsync(1);
        Assert.Empty(problems);
    }

    [Fact]
    public async Task The_browser_takes_over_all_kinds_of_markup_from_DotNet()
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Apps["Cases"] });
        var page = await context.NewPageAsync();
        var problems = new List<string>();
        page.PageError += (_, error) => problems.Add(error);
        await page.AddInitScriptAsync("""
            document.addEventListener('DOMContentLoaded', () => {
              document.querySelectorAll('#root *').forEach(e => { e.fromServer = true })
              window.textFromServer = document.querySelector('#root').innerText
            })
            """);
        await page.GotoAsync("/cases");

        var button = page.GetByRole(AriaRole.Button);
        await button.ClickAsync();
        await Assertions.Expect(button).ToHaveTextAsync("Clicked 1 times");
        await Assertions.Expect(page.GetByText("classes")).ToHaveClassAsync("one $two active a-b");

        Assert.True(await page.EvaluateAsync<bool>("[...document.querySelectorAll('#root *')].every(e => e.fromServer)"));
        Assert.Equal(
            await page.EvaluateAsync<string>("textFromServer.replace('Clicked 0', 'Clicked 1')"),
            await page.EvaluateAsync<string>("document.querySelector('#root').innerText"));
        Assert.Empty(problems);
    }

    [Theory]
    [InlineData("React")]
    [InlineData("Solid")]
    [InlineData("Glimt")]
    public async Task The_page_can_be_read_without_JavaScript(string app)
    {
        await using var context = await fixture.Browser.NewContextAsync(
            new() { BaseURL = fixture.Apps[app], JavaScriptEnabled = false });
        var page = await context.NewPageAsync();

        await page.GotoAsync("/orders");

        await Assertions.Expect(page).ToHaveTitleAsync("Ordrar");
        await Assertions.Expect(page.GetByRole(AriaRole.Cell, new() { Name = "Norrlands Trä" })).ToBeVisibleAsync();
    }
}
