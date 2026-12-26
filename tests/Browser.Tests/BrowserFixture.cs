extern alias cases;
extern alias glimt;
extern alias solid;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Playwright;

[assembly: AssemblyFixture(typeof(Browser.Tests.BrowserFixture))]

namespace Browser.Tests;

/// <summary>Runs the sample apps on real ports, and a browser to visit them with. All tests share them.</summary>
public sealed class BrowserFixture : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _react = new();
    private readonly WebApplicationFactory<solid::Program> _solid = new();
    private readonly WebApplicationFactory<glimt::Program> _glimt = new();
    private readonly WebApplicationFactory<cases::Program> _cases = new();
    private IPlaywright? _playwright;

    public IBrowser Browser { get; private set; } = null!;

    /// <summary>The address of each sample app, by the name of what its pages are written in.</summary>
    public Dictionary<string, string> Apps { get; } = [];

    public async ValueTask InitializeAsync()
    {
        Apps["React"] = Start(_react);
        Apps["Solid"] = Start(_solid);
        Apps["Glimt"] = Start(_glimt);
        Apps["Cases"] = Start(_cases);

        // Set CHROMIUM_PATH to use a browser that is already installed.
        var path = Environment.GetEnvironmentVariable("CHROMIUM_PATH");
        if (path is null && Microsoft.Playwright.Program.Main(["install", "chromium"]) != 0)
        {
            throw new InvalidOperationException("Playwright could not install Chromium.");
        }

        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync(new() { ExecutablePath = path });
    }

    public async ValueTask DisposeAsync()
    {
        if (Browser is not null)
        {
            await Browser.DisposeAsync();
        }

        _playwright?.Dispose();
        await _react.DisposeAsync();
        await _solid.DisposeAsync();
        await _glimt.DisposeAsync();
        await _cases.DisposeAsync();
    }

    private static string Start<T>(WebApplicationFactory<T> app) where T : class
    {
        app.UseKestrel(0);
        app.StartServer();
        return app.ClientOptions.BaseAddress.ToString();
    }
}
