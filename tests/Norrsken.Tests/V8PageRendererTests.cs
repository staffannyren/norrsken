using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Norrsken.Tests;

/// <summary>Tests the V8 pool with small scripts in place of a built React app.</summary>
public sealed class V8PageRendererTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("norrsken").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task Stops_a_page_that_never_finishes_and_renders_the_next_one()
    {
        using var renderer = Create(
            "globalThis.__norrskenRender = page => { while (page === 'Stuck'); return page }",
            new() { MaxRenderers = 1, RenderTimeout = TimeSpan.FromMilliseconds(200) });

        var error = await Assert.ThrowsAsync<PageRenderException>(() => Render(renderer, "Stuck"));

        Assert.Equal("Stuck", error.Page);
        Assert.Contains("longer than 0.2 seconds", error.Message);
        Assert.Equal("Fine", await Render(renderer, "Fine"));
    }

    [Fact]
    public async Task Reports_the_page_and_the_JavaScript_error_and_keeps_the_renderer()
    {
        using var renderer = Create(
            """
            let count = 0
            globalThis.__norrskenRender = page => {
              count++
              if (page === 'Broken') throw new Error('no customer')
              return String(count)
            }
            """,
            new() { MaxRenderers = 1 });

        var error = await Assert.ThrowsAsync<PageRenderException>(() => Render(renderer, "Broken"));

        Assert.Contains("'Broken'", error.Message);
        Assert.Contains("no customer", error.Message);
        Assert.Contains("server.js", error.Message);
        Assert.Equal("2", await Render(renderer, "Fine"));
    }

    [Fact]
    public async Task Renders_at_most_MaxRenderers_pages_at_a_time()
    {
        // Each V8 instance counts its own pages, so a "1" is the first page of a new instance.
        using var renderer = Create(
            """
            let count = 0
            globalThis.__norrskenRender = () => {
              const end = Date.now() + 20
              while (Date.now() < end);
              return String(++count)
            }
            """,
            new() { MaxRenderers = 2 });

        var counts = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() => Render(renderer, "Any"))));

        Assert.Equal(2, counts.Count(c => c == "1"));
    }

    [Fact]
    public async Task A_cancelled_request_leaves_the_queue()
    {
        using var renderer = Create(
            "globalThis.__norrskenRender = page => { const end = Date.now() + 1000; while (page === 'Slow' && Date.now() < end); return page }",
            new() { MaxRenderers = 1 });
        var slow = Task.Run(() => Render(renderer, "Slow"), TestContext.Current.CancellationToken);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        using var request = new CancellationTokenSource(50);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => renderer.RenderAsync("Next", "{}", "en", request.Token));
        Assert.False(slow.IsCompleted);
        Assert.Equal("Slow", await slow);
    }

    private V8PageRenderer Create(string script, V8Options options)
    {
        Directory.CreateDirectory(Path.Combine(_root, "dist"));
        File.WriteAllText(Path.Combine(_root, "dist", "server.js"), script);
        return new(Options.Create(new NorrskenOptions()), Options.Create(options), new TestEnvironment(_root), NullLogger<V8PageRenderer>.Instance);
    }

    private static Task<string> Render(V8PageRenderer renderer, string page) =>
        renderer.RenderAsync(page, "{}", "en", TestContext.Current.CancellationToken);

    private sealed class TestEnvironment(string root) : IWebHostEnvironment
    {
        public string ContentRootPath { get; set; } = root;
        public string WebRootPath { get; set; } = root;
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Test";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
