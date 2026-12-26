using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.ClearScript;
using Microsoft.ClearScript.V8;
using Norrsken.Glimt.Generator;

namespace Norrsken.Glimt.Tests;

/// <summary>Runs C# both in .NET and as JavaScript.</summary>
internal static class Translation
{
    private const string Usings = """
        using System; using System.Collections.Generic; using System.Globalization; using System.Linq; using System.Threading.Tasks;
        using Norrsken.Glimt; using static Norrsken.Glimt.Markup; using static Norrsken.Glimt.Reactive;

        """;

    private static readonly ImmutableArray<MetadataReference> s_references =
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path))];

    /// <summary>What each public method in the class Test gives in .NET and in the browser.</summary>
    public static List<(string Method, string DotNet, string JavaScript)> Run(string code, CultureInfo culture)
    {
        var compilation = Compile(code);
        using var output = new MemoryStream();
        var result = compilation.Emit(output);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        var type = Assembly.Load(output.ToArray()).GetType("Test")!;

        using var engine = CreateEngine(culture);
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            return [.. type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).Select(method =>
            {
                var (name, script) = Translate(compilation, method.Name, out var errors);
                return errors.Count > 0
                    ? (method.Name, "", string.Join("\n", errors))
                    : (method.Name,
                        Try(() => Text(method.Invoke(null, null))),
                        Try(() => Text(engine.Evaluate($"(() => {{ {script}\nreturn {name}() }})()"))));
            })];
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        static string Text(object? value) => value switch
        {
            Task<string> task => task.GetAwaiter().GetResult(),
            Task<object> promise => Convert.ToString(promise.GetAwaiter().GetResult())!,
            _ => Convert.ToString(value)!,
        };

        static string Try(Func<string> run)
        {
            try
            {
                return run();
            }
            catch (TargetInvocationException)
            {
                return "throws";
            }
            catch (ScriptEngineException e)
            {
                // These are mistakes in the script, and not what a method throws.
                return Regex.IsMatch(e.Message, "^(Syntax|Reference|Type)Error") ? e.ErrorDetails : "throws";
            }
        }
    }

    /// <summary>What is wrong with the method Run in the class Test.</summary>
    public static List<string> Errors(string code)
    {
        var compilation = Compile(code);
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        Translate(compilation, "Run", out var errors);
        return errors;
    }

    /// <summary>An engine with client/dotnet.js as <c>net</c>, set to a culture.</summary>
    public static V8ScriptEngine CreateEngine(CultureInfo culture)
    {
        using var stream = typeof(View).Assembly.GetManifestResourceStream("dotnet.js")!;
        var library = new StreamReader(stream).ReadToEnd();
        var names = Regex.Matches(library, @"^export (?:const|let|(?:async )?function\*?) (\w+)", RegexOptions.Multiline).Select(m => m.Groups[1].Value);
        var engine = new V8ScriptEngine(V8ScriptEngineFlags.EnableTaskPromiseConversion);
        // V8 has no timers. Nothing here depends on how long they take.
        engine.Execute("globalThis.setTimeout = run => void Promise.resolve().then(run)");
        engine.Execute($"const net = (() => {{ {Regex.Replace(library, "^export ", "", RegexOptions.Multiline)}\nreturn {{ {string.Join(", ", names)} }} }})()");

        using var output = new MemoryStream();
        using (var json = new Utf8JsonWriter(output))
        {
            CultureJson.Write(json, culture);
        }

        engine.Execute($"net.setCulture({Encoding.UTF8.GetString(output.ToArray())})");
        return engine;
    }

    private static CSharpCompilation Compile(string code) => CSharpCompilation.Create(
        $"Test{Guid.NewGuid():N}",
        [CSharpSyntaxTree.ParseText(Usings + code, new CSharpParseOptions(LanguageVersion.Preview))],
        s_references,
        new(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    private static (string Name, string Script) Translate(CSharpCompilation compilation, string method, out List<string> errors)
    {
        var found = errors = [];
        var translator = new Translator(compilation, new Dictionary<string, Piece>(), (_, message) => found.Add(message));
        var result = translator.Single(compilation.GetTypeByMetadataName("Test")!.GetMembers(method).OfType<IMethodSymbol>().Single());
        Assert.False(translator.HasInvalidCode);
        return result;
    }
}
