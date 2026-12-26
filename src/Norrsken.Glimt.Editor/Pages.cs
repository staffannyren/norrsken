using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Norrsken.Glimt.Editor;

/// <summary>
/// A solution where the C# of the .csjsx files is ordinary files, in place of what the generator makes. The generator only
/// runs when a file is saved, and can't tell which character comes from where.
/// </summary>
internal sealed class Pages
{
    private const string Generator = "Norrsken.Glimt.Generator";

    // Most questions are about the same solution as the last one, with a few new characters in one file.
    private static readonly ConditionalWeakTable<Solution, Pages> s_latest = [];

    private readonly IReadOnlyList<Entry> _entries;

    private Pages(Solution solution, IReadOnlyList<Entry> entries) => (Solution, _entries) = (solution, entries);

    /// <param name="Page">The file as it is in the editor.</param>
    /// <param name="Saved">The file as it was saved.</param>
    /// <param name="ClassName">The name of the class with its markup.</param>
    /// <param name="Code">The C#.</param>
    /// <param name="Markup">The class with its markup.</param>
    private sealed record Entry(Page Page, SourceText Saved, string ClassName, DocumentId Code, DocumentId Markup);

    public Solution Solution { get; }

    /// <param name="solution">What the language server has.</param>
    /// <param name="open">The .csjsx files that may have changes that aren't saved, by path.</param>
    /// <param name="cancellation">When to stop.</param>
    public static async Task<Pages> GetAsync(Solution solution, IReadOnlyDictionary<string, string> open, CancellationToken cancellation)
    {
        var pages = s_latest.TryGetValue(solution, out var latest) ? latest : await CreateAsync(solution, cancellation);
        pages = pages.With(open);
        s_latest.AddOrUpdate(solution, pages);
        return pages;
    }

    private static async Task<Pages> CreateAsync(Solution solution, CancellationToken cancellation)
    {
        var entries = new List<Entry>();
        foreach (var project in solution.Projects)
        {
            var files = project.AdditionalDocuments.Where(d => d.FilePath?.EndsWith(".csjsx", StringComparison.Ordinal) == true).ToList();
            if (files.Count == 0)
            {
                continue;
            }

            foreach (var reference in project.AnalyzerReferences.Where(r => Path.GetFileNameWithoutExtension(r.FullPath) == Generator))
            {
                solution = solution.RemoveAnalyzerReference(project.Id, reference);
            }

            foreach (var file in files)
            {
                var className = $"Page{entries.Count}_Markup";
                var text = await file.GetTextAsync(cancellation);
                var page = new Page(file.FilePath!, className, text);
                var entry = new Entry(page, text, className, DocumentId.CreateNewId(project.Id), DocumentId.CreateNewId(project.Id));
                entries.Add(entry);
                solution = solution
                    .AddDocument(entry.Code, Path.GetFileName(page.CodePath), page.Code, filePath: page.CodePath)
                    .AddDocument(entry.Markup, $"{className}.g.cs", page.Markup);
            }
        }

        return new(solution, entries);
    }

    private Pages With(IReadOnlyDictionary<string, string> open)
    {
        var solution = Solution;
        var entries = _entries.ToArray();
        for (var i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            var text = open.TryGetValue(entry.Page.Path, out var unsaved) ? SourceText.From(unsaved) : entry.Saved;
            if (!text.ContentEquals(entry.Page.Source))
            {
                var page = new Page(entry.Page.Path, entry.ClassName, text);
                entries[i] = entry with { Page = page };
                solution = solution.WithDocumentText(entry.Code, page.Code).WithDocumentText(entry.Markup, page.Markup);
            }
        }

        return solution == Solution ? this : new(solution, entries);
    }

    /// <summary>A .csjsx file and its C#, or null when it isn't in a project that is loaded.</summary>
    public (Page Page, Document Document)? Find(string path) =>
        _entries.FirstOrDefault(e => e.Page.Path == path) is { } entry ? (entry.Page, Solution.GetDocument(entry.Code)!) : null;

    /// <summary>
    /// An ordinary C# file, or null when it isn't in a project that is loaded. It can be in several, and then the one with .csjsx
    /// files is what matters.
    /// </summary>
    public Document? FindCode(string path) => Solution.GetDocumentIdsWithFilePath(path)
        .OrderByDescending(id => InProject(id.ProjectId).Any()).Select(id => Solution.GetDocument(id)).FirstOrDefault(d => d is not null);

    /// <summary>The .csjsx file that a file with C# comes from, or null for other files.</summary>
    public Page? FromCode(string path) => _entries.FirstOrDefault(e => e.Page.CodePath == path)?.Page;

    public IEnumerable<Page> InProject(ProjectId project) => _entries.Where(e => e.Code.ProjectId == project).Select(e => e.Page);
}
