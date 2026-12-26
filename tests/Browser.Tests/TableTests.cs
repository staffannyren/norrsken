using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Browser.Tests;

/// <summary>Tests sorting and cells that can be changed, in the list of orders. They must be the same in each app.</summary>
public sealed class TableTests(BrowserFixture fixture)
{
    public static TheoryData<string> Apps => HeadlessTests.Apps;

    [Theory, MemberData(nameof(Apps))]
    public async Task A_table_is_sorted_by_its_headings(string app)
    {
        await using var visit = await Open(app);
        await Expect(Heading(visit, "Lagd")).ToHaveAttributeAsync("aria-sort", "ascending");

        await visit.Button("Kund").FocusAsync();
        await visit.Press("Enter");
        await Expect(Customers(visit)).ToHaveTextAsync(["Fjäll & Friluft", "Norrlands Trä", "Åkessons Bageri", "Östersunds Cykel"]);
        await Expect(Heading(visit, "Kund")).ToHaveAttributeAsync("aria-sort", "ascending");
        await Expect(visit.Page.Locator("[aria-sort]")).ToHaveCountAsync(1);
        await Expect(visit.Page.GetByRole(AriaRole.Status)).ToHaveTextAsync("Visar 4 av 4. Sorterat på Kund, stigande.");
        await Expect(visit.Button("Kund")).ToBeFocusedAsync();

        await visit.Press("Space");
        await Expect(Customers(visit)).ToHaveTextAsync(["Östersunds Cykel", "Åkessons Bageri", "Norrlands Trä", "Fjäll & Friluft"]);
        await Expect(Heading(visit, "Kund")).ToHaveAttributeAsync("aria-sort", "descending");

        // As numbers, and not as text.
        await visit.Button("Summa").ClickAsync();
        await Expect(Customers(visit)).ToHaveTextAsync(["Norrlands Trä", "Åkessons Bageri", "Östersunds Cykel", "Fjäll & Friluft"]);
        await Expect(Heading(visit, "Summa")).ToHaveAttributeAsync("aria-sort", "ascending");
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_cell_is_changed_with_the_keyboard(string app)
    {
        await using var visit = await Open(app);
        var total = visit.Page.GetByLabel("Summa");
        var note = visit.Page.GetByLabel("Notering");

        await visit.Button("1250,50 kr").FocusAsync();
        await visit.Press("Enter");
        await Expect(total).ToBeFocusedAsync();
        await Expect(total).ToHaveValueAsync(new Regex(@"^1250\.50?$"));

        // All of it is selected, so it is replaced.
        await visit.Page.Keyboard.TypeAsync("99.95");
        await visit.Press("Enter");
        await Expect(total).ToHaveCountAsync(0);
        await Expect(visit.Button("99,95 kr")).ToBeFocusedAsync();

        await visit.Press("Tab", "Enter");
        await Expect(note).ToHaveValueAsync("Lämnas vid lastkajen");
        await visit.Page.Keyboard.TypeAsync("Hämtas");
        await visit.Press("Tab");
        await Expect(visit.Button("Hämtas")).ToBeVisibleAsync();
        await Expect(visit.Button("8990,00 kr")).ToBeFocusedAsync();

        await visit.Press("Enter");
        await visit.Page.Keyboard.TypeAsync("1");
        await visit.Press("Escape");
        await Expect(visit.Button("8990,00 kr")).ToBeFocusedAsync();
        await Expect(total).ToHaveCountAsync(0);
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task Cells_are_changed_one_after_the_other_with_the_mouse(string app)
    {
        await using var visit = await Open(app);
        var total = visit.Page.GetByLabel("Summa");
        await visit.Button("Summa").ClickAsync();

        await visit.Button("430,00 kr").ClickAsync();
        await Expect(total).ToBeFocusedAsync();
        await total.FillAsync("5000");
        // The orders stay where they are, so that the click ends up where it should.
        await visit.Button("1250,50 kr").ClickAsync();
        await Expect(total).ToHaveValueAsync(new Regex(@"^1250\.50?$"));
        await Expect(total).ToBeFocusedAsync();
        await Expect(visit.Button("5000,00 kr")).ToBeVisibleAsync();
        await Expect(Customers(visit).First).ToHaveTextAsync("Norrlands Trä");

        // What was saved is still there when the orders are sorted and searched.
        await visit.Button("Summa").ClickAsync();
        await Expect(Customers(visit)).ToHaveTextAsync(["Fjäll & Friluft", "Norrlands Trä", "Östersunds Cykel", "Åkessons Bageri"]);
        await visit.Page.GetByLabel("Sök kund").FillAsync("öster");
        await Expect(Customers(visit)).ToHaveCountAsync(1);
        await visit.Page.GetByLabel("Sök kund").FillAsync("");
        await Expect(visit.Button("5000,00 kr")).ToBeVisibleAsync();
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task What_is_not_valid_is_not_saved_or_lost(string app)
    {
        await using var visit = await Open(app);
        var total = visit.Page.GetByLabel("Summa");
        await visit.Button("430,00 kr").ClickAsync();

        await total.FillAsync("-5");
        await visit.Press("Enter");
        await Expect(total).ToBeFocusedAsync();
        await visit.Press("Tab");
        await Expect(total).Not.ToBeFocusedAsync();
        await Expect(total).ToHaveValueAsync("-5");

        await total.PressAsync("Escape");
        await Expect(visit.Button("430,00 kr")).ToBeFocusedAsync();
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task A_cell_is_still_being_changed_after_a_look_in_another_window(string app)
    {
        await using var visit = await Open(app);
        var note = visit.Page.GetByLabel("Notering");
        await visit.Button("Ring före leverans").ClickAsync();
        await note.FillAsync("Ring 08");

        // The field has the focus in the page all the time.
        await note.EvaluateAsync("""
            input => {
              input.dispatchEvent(new FocusEvent('blur'))
              input.dispatchEvent(new FocusEvent('focusout', { bubbles: true }))
            }
            """);
        await visit.Page.Keyboard.TypeAsync("-1");
        await visit.Press("Enter");
        await Expect(visit.Button("Ring 08-1")).ToBeFocusedAsync();
    }

    [Theory, MemberData(nameof(Apps))]
    public async Task The_table_is_cards_on_a_phone(string app)
    {
        await using var phone = await Open(app, width: 320);
        await using var tablet = await Open(app, width: 768);

        // The parts of an order are beside each other in a table, and in three lines in a card.
        Assert.Equal(3, await Lines(phone));
        Assert.Equal(1, await Lines(tablet));
        foreach (var visit in new[] { phone, tablet })
        {
            Assert.False(await visit.Page.EvaluateAsync<bool>("document.documentElement.scrollWidth > innerWidth"));
            await visit.Button("Summa").ClickAsync();
            await Expect(Customers(visit).First).ToHaveTextAsync("Norrlands Trä");
            // What a screen reader gets to know, which depends on the CSS too.
            Assert.Equal(
                (Tables: 1, Rows: 5, ColumnHeaders: 5, RowHeaders: 4, Cells: 16),
                await Roles(visit));
        }
    }

    private Task<Visit> Open(string app, int width = 1280) => Visit.Open(fixture, app, "/orders", width: width);

    private static ILocator Heading(Visit visit, string name) =>
        visit.Page.GetByRole(AriaRole.Columnheader, new() { Name = name });

    private static ILocator Customers(Visit visit) => visit.Page.GetByRole(AriaRole.Rowheader);

    private static Task<int> Lines(Visit visit) => visit.Page.EvaluateAsync<int>("""
        () => {
          const middle = ({ top, bottom }) => Math.round((top + bottom) / 2)
          const order = document.querySelector('tbody tr')
          return new Set([...order.children].map(cell => middle(cell.getBoundingClientRect()))).size
        }
        """);

    private static async Task<(int Tables, int Rows, int ColumnHeaders, int RowHeaders, int Cells)> Roles(Visit visit)
    {
        var browser = await visit.Page.Context.NewCDPSessionAsync(visit.Page);
        var tree = await browser.SendAsync("Accessibility.getFullAXTree");
        var roles = tree!.Value.GetProperty("nodes").EnumerateArray()
            .Where(node => !node.GetProperty("ignored").GetBoolean())
            .Select(node => node.GetProperty("role").GetProperty("value").GetString())
            .ToLookup(role => role);
        return (roles["table"].Count(), roles["row"].Count(), roles["columnheader"].Count(), roles["rowheader"].Count(), roles["cell"].Count());
    }
}
