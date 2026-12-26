using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Norrsken.Glimt.Generator;

/// <summary>
/// Translates a page to JavaScript: its Page method, and everything in the project that it uses. What can't be translated
/// is an error where it is used.
/// </summary>
internal sealed class Translator(Compilation compilation, IReadOnlyDictionary<string, Piece> pieces, Action<Location, string> report)
{
    private readonly Dictionary<ISymbol, string> _names = new(SymbolEqualityComparer.Default);
    private readonly HashSet<string> _taken = [];
    private readonly Queue<Action> _work = new();
    private readonly List<string> _constants = [];
    private readonly Dictionary<string, string> _constantNames = [];
    private readonly StringBuilder _functions = new();
    private readonly HashSet<ISymbol> _used = new(SymbolEqualityComparer.Default);
    private readonly HashSet<SyntaxTree> _trees = [];
    private readonly SortedDictionary<string, INamedTypeSymbol> _modules = [];

    /// <summary>Whether something didn't compile. The C# compiler tells about that.</summary>
    public bool HasInvalidCode { get; set; }

    /// <summary>The files that the page has code from.</summary>
    public IEnumerable<string> Files => _trees.Select(t => t.GetRoot().GetLocation().GetMappedLineSpan().Path);

    /// <summary>The JavaScript files that the page uses from libraries: their names, and a type in the same assembly.</summary>
    public IReadOnlyDictionary<string, INamedTypeSymbol> Modules => _modules;

    /// <summary>The page as a JavaScript module, without its imports, and the C# that writes its view model as JSON.</summary>
    public (string Script, string Writer) Page(IMethodSymbol page, ITypeSymbol model)
    {
        var name = Function(page);
        Run();
        // Only what the page reads is sent, so this comes after the rest.
        var json = new ModelJson(this, _used);
        var read = json.Reader(model);
        var writer = json.Writer(model);
        var start = $"$.start(data => {name}({(read is null ? "data.model" : $"{read}(data.model)")}));\n";
        Run();
        var script = string.Concat(_constants) + _functions;
        if (Regex.IsMatch(script, @"\bnet\.(\w+Text|parse\w+)\b"))
        {
            start = start.Replace("data => ", "data => (net.setCulture(data.culture), ").Replace("));", ")));");
        }

        return (script + start, writer);
    }

    /// <summary>A method and everything that it uses, and the name that it has in JavaScript.</summary>
    public (string Name, string Script) Single(IMethodSymbol method)
    {
        var name = Function(method);
        Run();
        return (name, string.Concat(_constants) + _functions);
    }

    private void Run()
    {
        while (_work.Count > 0)
        {
            _work.Dequeue()();
        }
    }

    public void Error(IOperation operation, string message)
    {
        if (operation.Kind == OperationKind.Invalid || operation.Type?.TypeKind == TypeKind.Error)
        {
            HasInvalidCode = true;
            return;
        }

        Error(operation.Syntax.GetLocation(), message);
    }

    public void Error(Location location, string message) => report(location, message);

    // ---- Names

    /// <summary>A name for something outside functions. C# has no dollar signs, so it can't be the same as a local name.</summary>
    private string Name(ISymbol symbol, string prefix, string suffix, Action<string> define)
    {
        if (!_names.TryGetValue(symbol, out var name))
        {
            _names[symbol] = name = Unique(prefix + suffix);
            var final = name;
            _work.Enqueue(() => define(final));
        }

        return name;
    }

    private string Unique(string wanted)
    {
        wanted = Regex.Replace(wanted, @"[^\w$]", "_");
        var name = wanted;
        for (var i = 2; !_taken.Add(name); i++)
        {
            name = $"{wanted}${i}";
        }

        return name;
    }

    /// <summary>A value that is made once.</summary>
    public string Constant(string code)
    {
        if (!_constantNames.TryGetValue(code, out var name))
        {
            _constantNames[code] = name = $"${_constants.Count}";
            _constants.Add($"const {name} = {code};\n");
        }

        return name;
    }

    public void Emit(string function) => _functions.Append(function);

    public void Define(Action define) => _work.Enqueue(define);

    // ---- Members

    /// <summary>The name of the function for a method, an accessor or an operator.</summary>
    public string Function(IMethodSymbol method)
    {
        method = method.OriginalDefinition;
        method = method.PartialImplementationPart ?? method;
        var name = method.AssociatedSymbol is { } property ? $"{(method.MethodKind == MethodKind.PropertyGet ? "get" : "set")}${property.Name}" : method.Name;
        return Name(method, method.ContainingType.Name, "$" + name, final => Method(method, final));
    }

    /// <summary>JavaScript that a method or a property has been given instead of its C#.</summary>
    public static string? OwnJavaScript(ISymbol member) => (member is IMethodSymbol { AssociatedSymbol: { } property } ? property : member).GetAttributes()
        .FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "Norrsken.Glimt.JavaScriptAttribute")
        ?.ConstructorArguments.FirstOrDefault().Value as string;

    /// <summary>Why a method can't be translated, if it can't.</summary>
    public string? Problem(IMethodSymbol method)
    {
        method = method.OriginalDefinition;
        if (OwnJavaScript(method) is not null)
        {
            return null;
        }

        if (method.DeclaringSyntaxReferences.Length == 0)
        {
            var member = method.AssociatedSymbol ?? method;
            return Library.AdviceFor(member) is { } advice
                ? $"'{member.ContainingType.Name}.{member.Name}' can't be used in a page. {advice}"
                : $"'{member.ToDisplayString()}' isn't available in the browser.";
        }

        if (method.IsAbstract || method.IsVirtual)
        {
            return $"'{method.Name}' is virtual, which isn't supported in pages.";
        }

        return method.IsAsync ? $"'{method.Name}' is async, which isn't supported in pages." : null;
    }

    private void Method(IMethodSymbol method, string name)
    {
        if (OwnJavaScript(method) is { } code)
        {
            var names = method.Parameters.Select(p => p.Name);
            Emit($"function {name}({string.Join(", ", method.IsStatic ? names : names.Prepend("self"))}) {{\n  return ({code});\n}}\n");
            foreach (var module in method.ContainingAssembly.GetAttributes()
                .Where(a => a.AttributeClass?.ToDisplayString() == "Norrsken.Glimt.JavaScriptModuleAttribute")
                .Select(a => (string)a.ConstructorArguments[0].Value!)
                .Where(module => Regex.IsMatch(code, $@"(?<![\w$.]){Regex.Escape(module)}\.")))
            {
                _modules[module] = method.ContainingType;
            }

            return;
        }

        var syntax = method.DeclaringSyntaxReferences[0].GetSyntax();
        var operation = Operation(syntax);
        var body = operation is IMethodBodyBaseOperation bodies ? bodies.BlockBody ?? bodies.ExpressionBody : operation as IBlockOperation;
        if (body is null)
        {
            Error(syntax.GetLocation(), $"'{method.Name}' can't be translated to JavaScript.");
            return;
        }

        var function = new FunctionTranslator(this, method);
        var parameters = method.Parameters.Select(function.Declare).ToList();
        if (!method.IsStatic)
        {
            parameters.Insert(0, "self");
        }

        Emit($"function {name}({string.Join(", ", parameters)}) {{\n{function.Body(body)}}}\n");
    }

    public IOperation? Operation(SyntaxNode syntax)
    {
        _trees.Add(syntax.SyntaxTree);
        return compilation.GetSemanticModel(syntax.SyntaxTree).GetOperation(syntax);
    }

    /// <summary>The name of the function that gives a static field its value the first time.</summary>
    public string Static(ISymbol member, IOperation use)
    {
        var isReadOnly = member is IFieldSymbol { IsReadOnly: true } or IPropertySymbol { SetMethod: null };
        if (!isReadOnly)
        {
            Error(use, $"'{member.Name}' is shared by all visitors on the server. Use a signal, or make it readonly.");
            return "undefined";
        }

        return Name(member, member.ContainingType.Name, "$" + member.Name, final =>
        {
            var function = new FunctionTranslator(this, null);
            Emit($"let {final}$value;\nconst {final} = () => {final}$value ??= {function.Lambda(() => Initial(function, member))};\n");
        }) + "()";
    }

    /// <summary>What a field or a property has from the start.</summary>
    private string Initial(FunctionTranslator function, ISymbol member)
    {
        var value = member.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() switch
        {
            VariableDeclaratorSyntax field => field.Initializer,
            PropertyDeclarationSyntax property => property.Initializer,
            _ => null,
        };
        return value is not null && Operation(value) is ISymbolInitializerOperation initializer
            ? function.Expression(initializer.Value)
            : Default(member.TypeOf(), member.Locations[0]);
    }

    /// <summary>The name of the function that makes an object.</summary>
    public string Constructor(IMethodSymbol constructor, IOperation use)
    {
        constructor = constructor.OriginalDefinition;
        var type = constructor.ContainingType;
        if (type.DeclaringSyntaxReferences.Length == 0)
        {
            Error(use, Library.AdviceFor(constructor) is { } advice
                ? $"'{type.Name}' can't be used in a page. {advice}"
                : $"'{type.ToDisplayString()}' isn't available in the browser.");
            return "undefined";
        }

        if (type.BaseType is { SpecialType: not (SpecialType.System_Object or SpecialType.System_ValueType) })
        {
            Error(use, $"'{type.Name}' inherits another class, which can't be created in a page.");
            return "undefined";
        }

        return Name(constructor, type.Name, "$new", final =>
        {
            var function = new FunctionTranslator(this, constructor);
            var parameters = constructor.Parameters.Select(function.Declare).ToList();
            var body = new StringBuilder();
            var syntax = constructor.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
            var isPrimary = syntax is TypeDeclarationSyntax;
            var data = type.Data().ToList();
            var values = data.Select(member => $"{member.Name}: "
                + (isPrimary && member.DeclaringSyntaxReferences[0].GetSyntax() is ParameterSyntax
                    ? parameters[constructor.Parameters.IndexOf(constructor.Parameters.First(p => p.Name == member.Name))]
                    : function.Lambda(() => Initial(function, member))));
            if (isPrimary && !type.IsRecord)
            {
                values = values.Concat(constructor.Parameters.Select((p, i) => $"{p.Name}$: {parameters[i]}"));
            }

            body.Append($"  const self = {{ {string.Join(", ", values)} }};\n");
            if (!isPrimary && syntax is not null && Operation(syntax) is IConstructorBodyOperation written)
            {
                if (written.Initializer is { } initializer && ((ConstructorDeclarationSyntax)syntax).Initializer is not null)
                {
                    Error(initializer, "A constructor that calls another constructor isn't supported in pages.");
                }

                body.Append(function.Body((written.BlockBody ?? written.ExpressionBody)!));
            }

            Emit($"function {final}({string.Join(", ", parameters)}) {{\n{body}  return self;\n}}\n");
        });
    }

    /// <summary>A template for markup, from the method that the generator has made for it.</summary>
    public string? Template(IMethodSymbol method) =>
        pieces.TryGetValue($"{method.ContainingType.Name}.{method.Name}", out var piece) ? Constant(piece.Browser()) : null;

    public void Use(ISymbol member) => _used.Add(member.OriginalDefinition);

    // ---- What depends on a type

    /// <summary>The value that a type has before it is given one.</summary>
    public string Default(ITypeSymbol type, Location location)
    {
        if (type.IsReferenceType || type.IsNullable())
        {
            return "null";
        }

        switch (type.Kind())
        {
            case Kind.Bool: return "false";
            case Kind.Char: return "\"\\u0000\"";
            case Kind.Integer or Kind.Double or Kind.Float or Kind.Enum or Kind.DateOnly: return "0";
            case Kind.Long or Kind.DateTime or Kind.TimeOnly or Kind.TimeSpan: return "0n";
            case Kind.Decimal: return Constant("net.decimal(\"0\")");
            case Kind.Guid: return "\"00000000-0000-0000-0000-000000000000\"";
            case Kind.Tuple or Kind.Pair:
                return $"[{string.Join(", ", ((INamedTypeSymbol)type).TypeArguments.Select(t => Default(t, location)))}]";
            default:
                Error(location, $"The default value of '{type.ToDisplayString()}' isn't supported in pages.");
                return "undefined";
        }
    }

    /// <summary>A function that compares two values, for sorting.</summary>
    public string Compare(ITypeSymbol type, Location location)
    {
        switch (type.Kind())
        {
            case Kind.String: return "net.compareText";
            case Kind.Decimal: return "net.decimalCompare";
            case Kind.Double or Kind.Float: return "net.compare";
            case var kind when kind.IsPlain(): return "net.compare";
            default:
                Error(location, $"'{type.ToDisplayString()}' can't be sorted in a page.");
                return "undefined";
        }
    }

    /// <summary>A function that tells if two values are the same.</summary>
    public string Equal(ITypeSymbol type, Location location)
    {
        var kind = type.Kind();
        if (kind.IsPlain() || kind is Kind.Double or Kind.Float)
        {
            return "net.equals";
        }

        switch (kind)
        {
            case Kind.Decimal:
                return "net.decimalEquals";
            case Kind.Tuple:
                return $"(a, b) => {string.Join(" && ", ((INamedTypeSymbol)type).TypeArguments.Select((t, i) => Same($"a[{i}]", $"b[{i}]", t, location)))}";
            case Kind.Object when type.IsRecord:
                if (type.DeclaringSyntaxReferences.Length == 0)
                {
                    Error(location, $"'{type.Name}' is in another project, so a page can't tell if two of them are the same.");
                }

                return Name(type, type.Name, "$equals", name =>
                {
                    var members = type.Data().ToList();
                    members.ForEach(Use);
                    var same = string.Concat(members.Select(m => " && " + Same($"a.{m.Name}", $"b.{m.Name}", m.TypeOf(), location)));
                    Emit($"function {name}(a, b) {{\n  return a === b || (a != null && b != null{same});\n}}\n");
                });
            case Kind.List or Kind.Map or Kind.Set or Kind.View or Kind.Object when type.IsReferenceType:
                return "net.equals";
            default:
                Error(location, $"A page can't tell if two '{type.ToDisplayString()}' are the same.");
                return "undefined";
        }
    }

    public string Same(string a, string b, ITypeSymbol type, Location location) =>
        type.Kind() is var kind && (kind.IsPlain() || kind is Kind.Double or Kind.Float) ? $"({a} === {b})" : $"{Wrap(Equal(type, location))}({a}, {b})";

    private static string Wrap(string function) => function.Contains("=>") ? $"({function})" : function;

    /// <summary>A function that makes something that is the same exactly when the values are, or null when they are it themselves.</summary>
    public string? Key(ITypeSymbol type, Location location)
    {
        var kind = type.Kind();
        if (kind.IsPlain() || kind is Kind.Double or Kind.Float || (kind == Kind.Object && type.IsReferenceType && !type.IsRecord && !type.IsAnonymousType))
        {
            return null;
        }

        IEnumerable<(string Value, ITypeSymbol Type)> parts;
        switch (kind)
        {
            case Kind.Decimal:
                return type.IsNullable() ? "x => net.maybe(x, net.decimalKey)" : "net.decimalKey";
            case Kind.Tuple:
                parts = ((INamedTypeSymbol)type).TypeArguments.Select((t, i) => ($"x[{i}]", t));
                break;
            case Kind.Object or Kind.Other when type.IsRecord || type.IsAnonymousType:
                var members = type.IsAnonymousType ? type.GetMembers().OfType<IPropertySymbol>().ToList<ISymbol>() : type.Data().ToList();
                members.ForEach(Use);
                parts = members.Select(m => ($"x.{m.Name}", m.TypeOf()));
                break;
            default:
                Error(location, $"'{type.ToDisplayString()}' can't be a key in a page.");
                return null;
        }

        return $"x => net.key([{string.Join(", ", parts.Select(p => Key(p.Type, location) is { } key ? $"{Wrap(key)}({p.Value})" : p.Value))}])";
    }

    /// <summary>The same as ToString() for a value that isn't null.</summary>
    public string Text(string value, ITypeSymbol type, Location location, string? format = null, string culture = "")
    {
        var kind = type.Kind();
        var isNumber = kind is Kind.Integer or Kind.Long or Kind.Double or Kind.Float or Kind.Decimal;
        var isDate = kind is Kind.DateOnly or Kind.DateTime or Kind.TimeOnly or Kind.DateTimeOffset;
        if (string.IsNullOrEmpty(format) || (isNumber && format is "G" or "g"))
        {
            switch (kind)
            {
                case Kind.String or Kind.Char or Kind.Guid: return value;
                case Kind.Bool: return $"({value} ? \"True\" : \"False\")";
                case Kind.Integer or Kind.Long: return $"net.integerText({value}{culture})";
                case Kind.Double: return $"net.doubleText({value}{culture})";
                case Kind.Float: return $"net.floatText({value}{culture})";
                case Kind.Decimal: return $"net.decimalText({value}{culture})";
                case Kind.TimeSpan: return $"net.spanText({value})";
                case Kind.Enum: return Names(value, type, location);
                case Kind.DateOnly: format = "d"; break;
                case Kind.TimeOnly: format = "t"; break;
                case Kind.DateTime: format = "G"; break;
                case Kind.DateTimeOffset when culture == "": return $"(net.dateText({value}[0], \"G\") + \" \" + net.dateText({value}[0], \"zzz\", undefined, {value}[1]))";
                default:
                    Error(location, $"A page can't make text of '{type.ToDisplayString()}'. Make it a string first.");
                    return "\"\"";
            }
        }

        if (isNumber && IsNumberFormat(format!, kind is Kind.Integer or Kind.Long))
        {
            return $"net.numberText({value}, {Js.String(format!)}{culture})";
        }

        if (isDate && IsDateFormat(format!, kind))
        {
            return kind switch
            {
                Kind.DateOnly => $"net.dateText(net.midnight({value}), {Js.String(format!)}{culture})",
                Kind.DateTimeOffset => $"net.dateText({value}[0], {Js.String(format!)}{(culture == "" ? ", undefined" : culture)}, {value}[1])",
                _ => $"net.dateText({value}, {Js.String(format!)}{culture})",
            };
        }

        Error(location, $"The format \"{format}\" isn't supported for '{type.ToDisplayString()}' in a page.");
        return "\"\"";
    }

    private static bool IsNumberFormat(string format, bool isWhole) =>
        Regex.IsMatch(format, isWhole ? @"^[NFPCDX]\d{0,2}$" : @"^[NFPC]\d{0,2}$", RegexOptions.IgnoreCase)
        || (Regex.IsMatch(format, @"^(?:[^#0.,;%\\'""‰eE]|'[^']*')*#?[#0,]*[#0](\.[#0]*)?(?:[^#0.,;\\'""‰eE]|'[^']*')*$") && format.Count(c => c == '%') < 2
            && !Regex.IsMatch(format, @"^[A-Za-z]\d*$"));

    private static bool IsDateFormat(string format, Kind kind)
    {
        if (format.Length == 1)
        {
            return kind switch
            {
                Kind.DateOnly => "dDmMyY",
                Kind.TimeOnly => "tT",
                _ => "dDtTfFgGmMyYs",
            } is var letters && letters.Contains(format);
        }

        var code = Regex.Replace(format, @"'[^']*'|""[^""]*""|\\.", "");
        var others = kind switch { Kind.DateOnly => "Hhmsftz", Kind.TimeOnly => "dMyz", Kind.DateTime => "z", _ => "" };
        return !code.Any(c => "FKg'\"\\".Contains(c) || others.Contains(c));
    }

    private string Names(string value, ITypeSymbol type, Location location)
    {
        type = type.NotNull();
        if (type.GetAttributes().Any(a => a.AttributeClass?.Name == "FlagsAttribute"))
        {
            Error(location, $"A page can't make text of '{type.Name}', since it can have several values at once.");
        }

        var names = type.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue)
            .GroupBy(f => f.ConstantValue).Select(g => $"{Js.String(Convert.ToString(g.Key, CultureInfo.InvariantCulture))}: {Js.String(g.First().Name)}");
        return $"({Constant($"{{ {string.Join(", ", names)} }}")}[{value}] ?? net.integerText({value}))";
    }
}
