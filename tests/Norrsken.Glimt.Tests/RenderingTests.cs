using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Norrsken.Glimt.Tests;

/// <summary>
/// SolidJS can only take over HTML that is exactly like its own. These tests fail if a new version of SolidJS makes
/// something else than .NET does.
/// </summary>
public class RenderingTests
{
    [Theory]
    [InlineData("/cases")]
    [InlineData("/table?rows=120")]
    public async Task Dotnet_renders_the_same_HTML_as_SolidJS(string url)
    {
        var html = await Render("DotNet", url);

        Assert.Contains("data-hk", html);
        Assert.Equal(await Render("V8", url), html);
    }

    [Fact]
    public async Task A_page_with_a_component_from_npm_renders_in_V8() =>
        Assert.Contains("lucide-house", await Render("DotNet", "/npm"));

    [Fact]
    public async Task Text_can_not_become_HTML() =>
        Assert.DoesNotContain("Åsa & \"Bo\" <b>", (await Render("V8", "/cases")).Split("norrsken-props")[0]);

    private static async Task<string> Render(string renderer, string url)
    {
        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("Renderer", renderer));
        return await app.CreateClient().GetStringAsync(url, TestContext.Current.CancellationToken);
    }
}
