using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Text;

namespace Norrsken.Glimt.Editor;

/// <summary>What an editor asks about a .csjsx file, or about a name in a C# file.</summary>
/// <param name="Kind">What it wants to know.</param>
/// <param name="Path">The file.</param>
/// <param name="Open">What the open .csjsx files have in them, by path. They may not be saved.</param>
/// <param name="Line">The line in the file, from 0.</param>
/// <param name="Character">The character on the line, from 0.</param>
/// <param name="Typed">The character that made the editor ask for suggestions, or null when someone asked for them.</param>
/// <param name="Name">The new name, or the suggestion to describe.</param>
internal sealed record Question(
    string Kind, string Path, Dictionary<string, string> Open, int Line = 0, int Character = 0, char? Typed = null, string? Name = null);

/// <summary>
/// Answers questions about .csjsx files inside Microsoft's C# language server, which finds this class by its interface.
/// The extension in src/csjsx asks them. The server knows all about the C# files but the names that .csjsx files have in common
/// with them.
/// </summary>
public sealed class EditorHandler : IExtensionWorkspaceMessageHandler<JsonElement, JsonElement>
{
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    /// <summary>Answers a <see cref="Question"/>.</summary>
    public async Task<JsonElement> ExecuteAsync(JsonElement message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        JsonSerializer.SerializeToElement(
            await AnswerAsync(message.Deserialize<Question>(s_json)!, context.Solution, cancellationToken), s_json);

    /// <summary>The answer, or <c>isLoaded: false</c> when the file isn't in a project that the server has loaded.</summary>
    internal static async Task<object> AnswerAsync(Question question, Solution solution, CancellationToken cancellation)
    {
        var pages = await Pages.GetAsync(solution, question.Open, cancellation);
        var line = new LinePosition(question.Line, question.Character);
        if (pages.Find(question.Path) is not var (page, document))
        {
            return pages.FindCode(question.Path) is { } code
                ? new { IsLoaded = true, Answer = await AnswerAsync(question, pages, await Spot.InCodeAsync(code, line, cancellation), cancellation) }
                : new { IsLoaded = false };
        }

        var position = page.Source.Lines.GetPosition(line);
        object? answer = question.Kind switch
        {
            "completion" => await Completions.FindAsync(page, document, position, question.Typed, cancellation),
            "description" => await Completions.DescribeAsync(question.Name!, cancellation),
            "problems" => await Problems.FindAsync(pages, page, document, cancellation),
            "hover" => await Symbols.DescribeAsync(page, document, position, cancellation),
            _ => await AnswerAsync(question, pages, new(document, page.ToCode(position), page.Source, position), cancellation),
        };
        return new { IsLoaded = true, Answer = answer };
    }

    /// <summary>What can be asked about a name in either kind of file.</summary>
    private static async Task<object?> AnswerAsync(Question question, Pages pages, Spot spot, CancellationToken cancellation) => question.Kind switch
    {
        "definition" => await Symbols.DefinitionAsync(pages, spot, cancellation),
        "references" => await Symbols.ReferencesAsync(pages, spot, cancellation),
        "name" => await Symbols.NameAsync(pages, spot, cancellation),
        "rename" => await Symbols.RenameAsync(pages, spot, question.Name!, cancellation),
        _ => throw new ArgumentException($"Unknown question: {question.Kind}", nameof(question)),
    };
}
