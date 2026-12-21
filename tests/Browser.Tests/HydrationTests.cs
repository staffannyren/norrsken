using Microsoft.Playwright;

namespace Browser.Tests;

public sealed class HydrationTests(BrowserFixture fixture) : IClassFixture<BrowserFixture>
{
    [Fact]
    public async Task React_takes_over_the_page_without_errors()
    {
        await using var context = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.BaseUrl });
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

        // Marks the server's heading, to see that React keeps the element instead of making a new one.
        await page.AddInitScriptAsync(
            "document.addEventListener('DOMContentLoaded', () => { document.querySelector('h1').fromServer = true })");
        await page.GotoAsync("/orders");
        await Assertions.Expect(page.GetByRole(AriaRole.Row)).ToHaveCountAsync(5);

        await page.GetByLabel("Sök kund").FillAsync("öster");

        await Assertions.Expect(page.GetByRole(AriaRole.Row)).ToHaveCountAsync(2);
        await Assertions.Expect(page.GetByText("Visar 1 av 4")).ToBeVisibleAsync();
        Assert.True(await page.EvaluateAsync<bool>("document.querySelector('h1').fromServer === true"));
        Assert.Equal(1, await page.Locator("title").CountAsync());
        Assert.Empty(problems);
    }

    [Fact]
    public async Task The_page_can_be_read_without_JavaScript()
    {
        await using var context = await fixture.Browser.NewContextAsync(
            new() { BaseURL = fixture.BaseUrl, JavaScriptEnabled = false });
        var page = await context.NewPageAsync();

        await page.GotoAsync("/orders");

        await Assertions.Expect(page).ToHaveTitleAsync("Ordrar");
        await Assertions.Expect(page.GetByRole(AriaRole.Cell, new() { Name = "Norrlands Trä" })).ToBeVisibleAsync();
    }
}
