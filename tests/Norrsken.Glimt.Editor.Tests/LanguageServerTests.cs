using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Norrsken.Glimt.Editor.Tests;

/// <summary>Asks Microsoft's server, in the same way as the extension in src/csjsx does through the C# extension.</summary>
public sealed class LanguageServerTests : IDisposable
{
    private static readonly string s_root = FindRoot();

    private readonly Process _server = Start();
    private int _id;

    [Fact]
    public async Task Answers_inside_the_server()
    {
        var path = Path.Combine(s_root, "tests", "Glimt.App", "Pages", "Cases.csjsx");
        await AskAsync("initialize", new { processId = Environment.ProcessId, capabilities = new { } });
        await SendAsync(new { jsonrpc = "2.0", method = "initialized", @params = new { } });
        await SendAsync(new
        {
            jsonrpc = "2.0",
            method = "project/open",
            @params = new { projects = new[] { new Uri(Path.Combine(s_root, "tests", "Glimt.App", "Glimt.App.csproj")) } },
        });
        await ReadAsync(m => (string?)m["method"] == "workspace/projectInitializationComplete");

        var handlers = await AskAsync("server/_vs_activateExtension", new { assemblyFilePath = typeof(EditorHandler).Assembly.Location });
        Assert.Equal(typeof(EditorHandler).FullName, (string?)handlers["workspaceMessageHandlers"]![0]);

        var source = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        Assert.Empty((await AskHandlerAsync("problems", path, source))!.AsArray());

        var typed = source[..source.IndexOf("return <", StringComparison.Ordinal)] + "return <p>{model.";
        var suggestions = await AskHandlerAsync("completion", path, typed);
        Assert.Contains("ToString", suggestions!["items"]!.AsArray().Select(i => (string?)i!["label"]));
        Assert.Contains("GLIMT001", (await AskHandlerAsync("problems", path, typed))!.AsArray().Select(p => (string?)p!["id"]));
        Assert.Contains("model", (string?)(await AskHandlerAsync("hover", path, typed[..^1]))!["code"]);
        Assert.Equal(path, (string?)Assert.Single((await AskHandlerAsync("definition", path, typed[..^1]))!.AsArray())!["path"]);

        // A name in a C# file. The server finds it in the code that the page is turned into, and the extension takes the page instead.
        var modelPath = Path.Combine(s_root, "tests", "Glimt.App", "Program.cs");
        var model = await File.ReadAllTextAsync(modelPath, TestContext.Current.CancellationToken);
        var before = model[..(model.IndexOf("record CasesModel(", StringComparison.Ordinal) + "record CasesModel".Length)];
        var found = await AskAsync("textDocument/references", new
        {
            textDocument = new { uri = new Uri(modelPath) },
            position = new { line = before.Count(c => c == '\n'), character = before.Length - before.LastIndexOf('\n') - 1 },
            context = new { includeDeclaration = true },
        });
        Assert.Contains(found.AsArray(), p => Regex.IsMatch((string)p!["uri"]!, "^roslyn-source-generated://.*Cases.*Norrsken.Glimt.Generator"));
        Assert.Contains(path, (await AskHandlerAsync("references", modelPath, before))!.AsArray().Select(p => (string?)p!["path"]));
    }

    public void Dispose()
    {
        _server.Kill(entireProcessTree: true);
        _server.Dispose();
    }

    /// <summary>Asks about the end of a page.</summary>
    private async Task<JsonNode?> AskHandlerAsync(string kind, string path, string source)
    {
        var lines = source.Split('\n');
        var question = new Question(kind, path, new() { [path] = source }, lines.Length - 1, lines[^1].Length);
        var answer = await AskAsync("workspace/_vs_dispatchExtensionMessage", new
        {
            messageName = typeof(EditorHandler).FullName,
            message = JsonSerializer.Serialize(question, JsonSerializerOptions.Web),
        });
        Assert.Null(answer["extensionException"]);
        return JsonNode.Parse((string)answer["response"]!)!["answer"];
    }

    private async Task<JsonNode> AskAsync(string method, object parameters)
    {
        var id = ++_id;
        await SendAsync(new { jsonrpc = "2.0", id, method, @params = parameters });
        var answer = await ReadAsync(m => m["method"] is null && (int?)m["id"] == id);
        Assert.Null(answer["error"]);
        return answer["result"]!;
    }

    private async Task SendAsync(object message)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message);
        await _server.StandardInput.BaseStream.WriteAsync((byte[])[.. Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n"), .. body]);
        await _server.StandardInput.BaseStream.FlushAsync();
    }

    /// <summary>Reads until a message that the test waits for, and says no to what the server asks for.</summary>
    private async Task<JsonNode> ReadAsync(Func<JsonNode, bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(1));
        var output = _server.StandardOutput.BaseStream;
        while (true)
        {
            var header = new StringBuilder();
            var next = new byte[1];
            while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                await output.ReadExactlyAsync(next, timeout.Token);
                header.Append((char)next[0]);
            }

            var length = header.ToString().Split("\r\n").Single(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)).Split(':')[1];
            var body = new byte[int.Parse(length)];
            await output.ReadExactlyAsync(body, timeout.Token);
            var message = JsonNode.Parse(body)!;
            if (isExpected(message))
            {
                return message;
            }

            if (message["id"] is { } id && message["method"] is not null)
            {
                await SendAsync(new { jsonrpc = "2.0", id, error = new { code = -32601, message = "Not here." } });
            }
        }
    }

    private static Process Start()
    {
        var tools = typeof(LanguageServerTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "LanguageServer").Value!;
        var server = Directory.EnumerateFiles(tools, "Microsoft.CodeAnalysis.LanguageServer.dll", SearchOption.AllDirectories).Single();
        return Process.Start(new ProcessStartInfo("dotnet", [server, "--stdio", "--telemetryLevel", "off", "--extensionLogDirectory", Path.GetTempPath()])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
    }

    private static string FindRoot()
    {
        var directory = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(directory, "Norrsken.slnx")))
        {
            directory = Path.GetDirectoryName(directory)!;
        }

        return directory;
    }
}
