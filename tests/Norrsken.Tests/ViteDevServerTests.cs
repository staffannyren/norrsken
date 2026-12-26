using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Norrsken.Tests;

/// <summary>Tests what .NET does with the dev server's answers. The tests in Browser.Tests use the real one.</summary>
public sealed class ViteDevServerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("norrsken").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task Gets_the_page_from_the_dev_server()
    {
        await using var vite = await Start(request => new { html = $"<html>{request.GetProperty("page")} {request.GetProperty("props")}</html>", head = "<script>" });

        var rendered = await Render(Environments.Development);

        Assert.Equal(("<html>Any {}</html>", "<script>"), rendered);
    }

    [Fact]
    public async Task Tells_what_is_wrong_with_the_page()
    {
        await using var vite = await Start(_ => new { head = "<script>", error = "Expected </h1>" });

        var error = await Assert.ThrowsAsync<PageRenderException>(() => Render(Environments.Development));

        Assert.Equal("The page 'Any' could not be rendered. Expected </h1>", error.Message);
    }

    [Fact]
    public async Task Is_not_used_when_it_has_stopped()
    {
        await using (await Start(_ => new { html = "", head = "" }))
        {
        }

        Assert.Null(await Render(Environments.Development));
    }

    [Fact]
    public async Task Is_not_used_outside_development()
    {
        await using var vite = await Start(_ => new { html = "", head = "" });

        Assert.Null(await Render(Environments.Production));
    }

    private async Task<WebApplication> Start(Func<JsonElement, object> answer)
    {
        var app = WebApplication.CreateSlimBuilder().Build();
        app.Urls.Add("http://127.0.0.1:0");
        app.MapPost("/render", (JsonElement request) => Results.Json(answer(request)));
        await app.StartAsync(TestContext.Current.CancellationToken);
        Directory.CreateDirectory(Path.Combine(_root, "dist"));
        File.WriteAllText(Path.Combine(_root, "dist", "dev-server"), $"{app.Urls.Single()}/render");
        return app;
    }

    private async Task<(string Html, string HeadTags)?> Render(string environment)
    {
        using var server = new ViteDevServer(Options.Create(new NorrskenOptions()), new TestEnvironment(_root, environment));
        return await server.RenderAsync("Any", "{}", "en", TestContext.Current.CancellationToken);
    }
}
