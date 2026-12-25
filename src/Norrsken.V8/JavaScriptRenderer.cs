namespace Norrsken;

/// <summary>Renders a page with Vite's dev server when it is running, and otherwise from the build.</summary>
internal sealed class JavaScriptRenderer(ViteDevServer devServer, ViteBuild build, V8PageRenderer v8) : IJavaScriptRenderer
{
    /// <inheritdoc />
    public async Task<(string Html, string HeadTags)> RenderAsync(
        string page, string propsJson, string language, CancellationToken cancellationToken)
    {
        if (await devServer.RenderAsync(page, propsJson, language, cancellationToken) is { } rendered)
        {
            return rendered;
        }

        var headTags = build.HeadTags(page);
        return (await v8.RenderAsync(page, propsJson, language, cancellationToken), headTags);
    }
}
