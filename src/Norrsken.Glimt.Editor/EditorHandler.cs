using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Text;

namespace Norrsken.Glimt.Editor;

/// <summary>What an editor asks about a .csjsx file.</summary>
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
/// The extension in src/csjsx asks them.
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
        if (pages.Find(question.Path) is not var (page, document))
        {
            return new { IsLoaded = false };
        }

        var position = page.Source.Lines.GetPosition(new(question.Line, question.Character));
        object? answer = question.Kind switch
        {
            "completion" => await Completions.FindAsync(page, document, position, question.Typed, cancellation),
            "description" => await Completions.DescribeAsync(question.Name!, cancellation),
            "problems" => await Problems.FindAsync(pages, page, document, cancellation),
            "hover" => await Symbols.DescribeAsync(page, document, position, cancellation),
            "definition" => await Symbols.DefinitionAsync(pages, page, document, position, cancellation),
            "references" => await Symbols.ReferencesAsync(pages, page, document, position, cancellation),
            "name" => await Symbols.NameAsync(page, document, position, cancellation),
            "rename" => await Symbols.RenameAsync(pages, page, document, position, question.Name!, cancellation),
            _ => throw new ArgumentException($"Unknown question: {question.Kind}", nameof(question)),
        };
        return new { IsLoaded = true, Answer = answer };
    }
}
