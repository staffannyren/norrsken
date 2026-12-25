using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.ClearScript;
using Microsoft.ClearScript.V8;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Norrsken;

/// <summary>
/// Renders pages in a pool of V8 instances. An instance renders one page at a time.
/// </summary>
internal sealed class V8PageRenderer : IJavaScriptRenderer, IDisposable
{
    private readonly ConcurrentBag<V8ScriptEngine> _idle = [];
    private readonly SemaphoreSlim _slots;
    private readonly Lazy<string> _bundle;
    private readonly TimeSpan _timeout;
    private readonly ILogger _logger;

    public V8PageRenderer(
        IOptions<NorrskenOptions> norrsken, IOptions<V8Options> options, IWebHostEnvironment environment, ILogger<V8PageRenderer> logger)
    {
        var path = Path.Combine(environment.ContentRootPath, norrsken.Value.BuildPath, "server.js");
        _bundle = new(() => File.ReadAllText(path));
        _slots = new(options.Value.MaxRenderers);
        _timeout = options.Value.RenderTimeout;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<string> RenderAsync(string page, string propsJson, string language, CancellationToken cancellationToken)
    {
        await _slots.WaitAsync(cancellationToken);
        try
        {
            if (!_idle.TryTake(out var engine))
            {
                engine = CreateEngine();
            }

            var reusable = false;
            try
            {
                var html = Render(engine, page, propsJson, language, out reusable);
                return html;
            }
            finally
            {
                if (reusable)
                {
                    _idle.Add(engine);
                }
                else
                {
                    engine.Dispose();
                }
            }
        }
        finally
        {
            _slots.Release();
        }
    }

    private string Render(V8ScriptEngine engine, string page, string propsJson, string language, out bool reusable)
    {
        using var timeout = new CancellationTokenSource(_timeout);
        var interrupt = timeout.Token.Register(engine.Interrupt);
        try
        {
            return (string)engine.Invoke("__norrskenRender", page, propsJson, language);
        }
        catch (ScriptInterruptedException e)
        {
            throw new PageRenderException(page, $"It took longer than {_timeout.TotalSeconds:0.###} seconds.", e);
        }
        catch (ScriptEngineException e)
        {
            throw new PageRenderException(page, e.ErrorDetails ?? e.Message, e);
        }
        finally
        {
            // Waits for a running callback, so that a late interrupt can't hit the next page.
            interrupt.Dispose();
            reusable = !timeout.IsCancellationRequested;
        }
    }

    private V8ScriptEngine CreateEngine()
    {
        var engine = new V8ScriptEngine();
        try
        {
            engine.AddHostObject("__norrskenLog", new Action<string, string>(Log));
            engine.Execute("server.js", _bundle.Value);
            return engine;
        }
        catch
        {
            engine.Dispose();
            throw;
        }
    }

    private void Log(string level, string message) =>
        _logger.Log(
            level switch { "error" => LogLevel.Error, "warn" => LogLevel.Warning, _ => LogLevel.Information },
            "{Message}",
            message);

    public void Dispose()
    {
        while (_idle.TryTake(out var engine))
        {
            engine.Dispose();
        }

        _slots.Dispose();
    }
}
