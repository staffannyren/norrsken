extern alias solid;

using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Browser.Tests;

/// <summary>Changes the source of a page while Vite's dev server is running, in a copy of the sample app.</summary>
public sealed class DevServerTests(BrowserFixture fixture) : IClassFixture<BrowserFixture>
{
    [Fact]
    public Task A_saved_React_page_changes_in_the_browser_and_keeps_its_state() =>
        Run<Program>(async (page, save) =>
        {
            save("<h1>Ordrar</h1>", "<h1>Alla ordrar</h1>");

            await Assertions.Expect(page.GetByRole(AriaRole.Heading)).ToHaveTextAsync("Alla ordrar");
            await Assertions.Expect(page.GetByLabel("Sök kund")).ToHaveValueAsync("öster");
            await Assertions.Expect(page.GetByRole(AriaRole.Row)).ToHaveCountAsync(2);
        });

    [Fact]
    public Task A_saved_Solid_page_changes_in_the_browser() =>
        Run<solid::Program>(async (page, save) =>
        {
            save("<h1>Ordrar</h1>", "<h1>Alla ordrar</h1>");

            await Assertions.Expect(page.GetByRole(AriaRole.Heading)).ToHaveTextAsync("Alla ordrar");
        });

    private async Task Run<T>(Func<IPage, Action<string, string>, Task> test) where T : class
    {
        await using var app = new WebApplicationFactory<T>();
        var sample = app.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
        // The copy is inside the sample, so that it finds the same npm packages.
        var copy = Path.Combine(sample, "obj", "dev-server-test");
        if (Directory.Exists(copy))
        {
            Directory.Delete(copy, recursive: true);
        }

        foreach (var file in Directory.GetFiles(sample, "*.json").Append(Path.Combine(sample, "vite.config.ts"))
            .Concat(Directory.GetFiles(Path.Combine(sample, "Pages"), "*", SearchOption.AllDirectories)))
        {
            var target = Path.Combine(copy, Path.GetRelativePath(sample, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        using var vite = Process.Start(new ProcessStartInfo("node", [Path.Combine(sample, "..", "..", "node_modules", "vite", "bin", "vite.js"), "--port", "0"])
        {
            WorkingDirectory = copy,
        })!;
        try
        {
            for (var i = 0; !File.Exists(Path.Combine(copy, "dist", "dev-server")); i++)
            {
                Assert.True(i < 200 && !vite.HasExited, "Vite's dev server did not start.");
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }

            await using var copied = app.WithWebHostBuilder(builder => builder.UseContentRoot(copy));
            copied.UseKestrel(0);
            copied.StartServer();
            var page = await fixture.Browser.NewPageAsync(new() { BaseURL = copied.ClientOptions.BaseAddress.ToString() });
            var problems = new List<string>();
            page.PageError += (_, error) => problems.Add(error);
            page.Console += (_, message) =>
            {
                if (message.Type is "error" or "warning" && !message.Location.EndsWith("/favicon.ico:0:0"))
                {
                    problems.Add(message.Text);
                }
            };
            await page.GotoAsync("/orders", new() { WaitUntil = WaitUntilState.NetworkIdle });
            await page.GetByLabel("Sök kund").FillAsync("öster");
            await Assertions.Expect(page.GetByRole(AriaRole.Row)).ToHaveCountAsync(2);

            var source = Path.Combine(copy, "Pages", "Orders", "Index.tsx");
            await test(page, (from, to) => File.WriteAllText(source, File.ReadAllText(source).Replace(from, to)));

            Assert.Empty(problems);
            await page.CloseAsync();
        }
        finally
        {
            vite.Kill(entireProcessTree: true);
            await vite.WaitForExitAsync(CancellationToken.None);
        }
    }
}
