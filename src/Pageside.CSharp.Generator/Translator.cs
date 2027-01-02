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

namespace Pageside.CSharp.Generator;

/// <summary>
/// Translates a page or an island to JavaScript: its method, and everything in the project that it uses. What can't be translated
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
    private readonly List<(INamedTypeSymbol Type, IMethodSymbol Method, string Name, string Arguments, IOperation Use)> _calls = [];

    /// <summary>The names of the functions that call the server, by the class that the page uses and the method.</summary>
    private readonly Dictionary<ISymbol, Dictionary<ISymbol, string>> _callNames = new(SymbolEqualityComparer.Default);
    private WebJson? _json;

    /// <summary>Whether something didn't compile. The C# compiler tells about that.</summary>
    public bool HasInvalidCode { get; set; }

    /// <summary>The files that the page has code from.</summary>
    public IEnumerable<string> Files => _trees.Select(t => t.GetRoot().GetLocation().GetMappedLineSpan().Path);

    /// <summary>The JavaScript files that the page uses from libraries: their names, and a type in the same assembly.</summary>
    public IReadOnlyDictionary<string, INamedTypeSymbol> Modules => _modules;

    /// <summary>What reads and writes ordinary JSON.</summary>
    public WebJson Json => _json ??= new(this);

    /// <summary>
    /// The page as a JavaScript module, without its imports, and the C# that writes its view model as JSON and answers when it
    /// calls the server.
    /// </summary>
    /// <param name="page">The method Page.</param>
    /// <param name="model">The type of its first parameter.</param>
    /// <param name="path">What the addresses of the methods that it calls start with.</param>
    public (string Script, string Members) Page(IMethodSymbol page, ITypeSymbol model, string path) =>
        Module(page, path, "$.start(", json => ([Read(json, model, "data.model")], $$"""
            protected override void Write(global::System.Text.Json.Utf8JsonWriter json, {{model.ToDisplayString(ModelJson.FullName)}} model)
            {
                {{json.Write(model, "model")}}
            }

            """));

    /// <summary>The same for a component marked [Client], and the C# that writes what it is given.</summary>
    /// <param name="component">The method.</param>
    /// <param name="name">What it is called in the page.</param>
    public (string Script, string Members) Island(IMethodSymbol component, string name) =>
        Module(component, name, $"$.island({Js.String(name)}, ", json =>
        {
            var arguments = new List<string>();
            var writes = new List<string>();
            foreach (var parameter in component.Parameters)
            {
                var (type, index) = (parameter.Type, arguments.Count);
                if (type.IsForBrowser())
                {
                    arguments.Add("undefined");
                    writes.Add("json.WriteNullValue();");
                    continue;
                }

                arguments.Add(Read(json, type, $"data.values[{index}]"));
                writes.Add(json.Write(type, $"(({type.ToDisplayString(ModelJson.FullName)})arguments[{index}]!)", parameter.Locations[0]));
            }

            return (arguments, $$"""
                public override void Write(global::System.Text.Json.Utf8JsonWriter json, object?[] arguments)
                {
                    {{string.Join("\n    ", writes)}}
                }

                """);
        });

    private static string Read(ModelJson json, ITypeSymbol type, string value) => json.Reader(type) is { } read ? $"{read}({value})" : value;

    /// <summary>A module that starts a method, and the C# for what it is given.</summary>
    /// <param name="method">The method.</param>
    /// <param name="path">What the addresses of the methods that it calls start with.</param>
    /// <param name="start">The beginning of the call that starts it.</param>
    /// <param name="data">Gives the arguments, taken from <c>data</c>, and the C# that writes them.</param>
    private (string Script, string Members) Module(
        IMethodSymbol method, string path, string start, Func<ModelJson, (IReadOnlyList<string> Arguments, string Writer)> data)
    {
        var name = Function(method);
        Run();
        // Only what the code reads is sent, so this comes after the rest.
        var json = new ModelJson(this, _used);
        var (arguments, writer) = data(json);
        var members = writer + string.Concat(ServerCalls(json, path)) + json.Methods;
        Run();
        var script = string.Concat(_constants) + _functions;
        var call = $"{name}({string.Join(", ", arguments)})";
        return (Regex.IsMatch(script, @"\bnet\.(\w+Text|parse\w+)\b")
            ? $"{script}{start}data => (net.setCulture(data.culture), {call}));\n"
            : $"{script}{start}data => {call});\n", members);
    }

    /// <summary>A method and everything that it uses, and the name that it has in JavaScript.</summary>
    public (string Name, string Script) Single(IMethodSymbol method)
    {
        var name = Function(method);
        Run();
        return (name, string.Concat(_constants) + _functions);
    }

    /// <summary>The name of the function that calls a method on the server.</summary>
    /// <param name="instance">What it is called on. The method can be inherited, but then what is on this class still protects it.</param>
    /// <param name="method">The method.</param>
    /// <param name="use">Where the page uses it.</param>
    public string ServerCall(ITypeSymbol? instance, IMethodSymbol method, IOperation use)
    {
        var type = instance as INamedTypeSymbol;
        var problem = !method.ContainingType.IsServer() ? $"'{method.Name}' isn't in a class marked [Server]."
            : method.IsStatic || method.IsGenericMethod || method.ContainingType.IsGenericType || type is { IsGenericType: true } || method.DeclaredAccessibility != Accessibility.Public
                || method.Parameters.Any(p => p.RefKind != RefKind.None) || method.Parameters.Length > 16
                    ? $"The browser can't call '{method.Name}'. It must be public, and not static, generic or with ref parameters."
            : type?.IsServer() != true ? $"'{method.Name}' can't be called on '{instance?.Name}', since that isn't a class marked [Server]."
            : !method.ReturnType.IsTask() ? $"'{method.Name}' must return a Task, since the browser has to wait for the server."
            : null;
        if (problem is not null)
        {
            Error(use, problem);
            return "undefined";
        }

        if (!_callNames.TryGetValue(type!, out var names))
        {
            _callNames[type!] = names = new(SymbolEqualityComparer.Default);
        }

        return Name(names, method, type!.Name, "$" + method.Name, name =>
        {
            var arguments = method.Parameters.Where(p => !p.Type.IsCancellationToken())
                .Select(p => $"{Js.String($"{Js.String(p.Name)}:")} + {Json.Writer(p.Type, use)}({p.Name}$)");
            var json = $"\"{{\" + [{string.Join(", ", arguments)}].join() + \"}}\"";
            _calls.Add((type, method, name, TakesFiles(method) ? $"$http.withFiles(() => {json})" : json, use));
        });
    }

    private static bool TakesFiles(IMethodSymbol method) => method.Parameters.Any(p => p.Type.HasFiles());

    /// <summary>Makes the functions that call the server, and gives the C# that answers.</summary>
    private IEnumerable<string> ServerCalls(ModelJson json, string path)
    {
        if (_calls.Count == 0)
        {
            yield break;
        }

        // The types here are without what they say about null.
        yield return "\n#nullable disable\npublic override global::System.Collections.Generic.IReadOnlyList<global::Pageside.ServerCall> Calls() =>\n[\n";
        foreach (var (server, method, name, arguments, use) in _calls)
        {
            var type = server.ToDisplayString(ModelJson.FullName);
            // Those of the class itself come first, and then those that it inherits.
            var overload = WithBases(server).SelectMany(t => t.GetMembers(method.Name)).ToList().FindIndex(m => SymbolEqualityComparer.Default.Equals(m, method));
            var isAlone = _calls.All(c => c.Type.Name != server.Name || SymbolEqualityComparer.Default.Equals(c.Type, server));
            var address = $"{path}/{(isAlone ? server.Name : server.ToDisplayString())}.{method.Name}{(overload > 0 ? $"-{overload + 1}" : "")}";
            var token = method.Parameters.FirstOrDefault(p => p.Type.IsCancellationToken()) is { } last ? $"{last.Name}$" : "null";
            var result = ((INamedTypeSymbol)method.ReturnType).TypeArguments.FirstOrDefault();
            var read = result is not null && json.Reader(result) is { } reader ? $", {reader}" : "";
            Emit($"function {name}({string.Join(", ", method.Parameters.Select(p => $"{p.Name}$"))}) {{\n"
                + $"  return $http.call({Js.String(address)}, {arguments}, {token}{read});\n}}\n");

            var types = method.Parameters.Select(p => p.Type.ToDisplayString(ModelJson.FullName)).ToList();
            // Reflection can miss a method that dotnet watch has just added, but a delegate knows it.
            var found = $"((global::System.Func<{string.Concat(types.Select(t => $"{t}, "))}{method.ReturnType.ToDisplayString(ModelJson.FullName)}>)InBrowser<{type}>().@{method.Name}).Method";
            var call = $"await (({type})target).@{method.Name}({string.Join(", ", types.Select((t, i) => $"({t})arguments[{i}]"))});";
            var answer = result is null ? $"{call} return null;"
                : $"var result = {call} return json => {{ {json.Write(result, "result", use.Syntax.GetLocation())} }};";
            yield return $"    new({Js.String(address)}, typeof({type}), {found},\n"
                + $"        static async (target, arguments) => {{ {answer} }}{(TakesFiles(method) ? ", takesFiles: true" : "")}),\n";
        }

        yield return "];\n#nullable enable\n";

        static IEnumerable<INamedTypeSymbol> WithBases(INamedTypeSymbol type)
        {
            for (var current = type; current is not null; current = current.BaseType)
            {
                yield return current;
            }
        }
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
    private string Name(ISymbol symbol, string prefix, string suffix, Action<string> define) => Name(_names, symbol, prefix, suffix, define);

    private string Name(Dictionary<ISymbol, string> names, ISymbol symbol, string prefix, string suffix, Action<string> define)
    {
        if (!names.TryGetValue(symbol, out var name))
        {
            names[symbol] = name = Unique(prefix + suffix);
            var final = name;
            _work.Enqueue(() => define(final));
        }

        return name;
    }

    public string Unique(string wanted)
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
        .FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "Pageside.CSharp.JavaScriptAttribute")
        ?.ConstructorArguments.FirstOrDefault().Value as string;

    /// <summary>The JavaScript files that a method's own JavaScript uses, from the library that it is in.</summary>
    public static IEnumerable<string> ModulesIn(IMethodSymbol method, string code) => method.ContainingAssembly.GetAttributes()
        .Where(a => a.AttributeClass?.ToDisplayString() == "Pageside.CSharp.JavaScriptModuleAttribute")
        .Select(a => (string)a.ConstructorArguments[0].Value!)
        .Where(module => Regex.IsMatch(code, $@"(?<![\w$.]){Regex.Escape(module)}\."));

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
                ? $"'{member.ContainingType.Name}.{member.Name}' can't be used in the browser. {advice}"
                : $"'{member.ToDisplayString()}' isn't available in the browser.";
        }

        if (method.IsAbstract || method.IsVirtual)
        {
            return $"'{method.Name}' is virtual, which isn't supported in the browser.";
        }

        return null;
    }

    private void Method(IMethodSymbol method, string name)
    {
        if (OwnJavaScript(method) is { } code)
        {
            var names = method.Parameters.Select(p => p.Name);
            Emit($"function {name}({string.Join(", ", method.IsStatic ? names : names.Prepend("self"))}) {{\n  return ({code});\n}}\n");
            foreach (var module in ModulesIn(method, code))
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
        function.Declare(method.Parameters);
        var written = function.Body(body);
        var self = method.IsStatic ? "" : method.Parameters.Length == 0 ? "self" : "self, ";
        Emit($"{FunctionTranslator.Async(method)}function {name}({self}{function.Parameters(method)}) {{\n{written}}}\n");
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
                ? $"'{type.Name}' can't be used in the browser. {advice}"
                : $"'{type.ToDisplayString()}' isn't available in the browser.");
            return "undefined";
        }

        if (type.BaseType is { SpecialType: not (SpecialType.System_Object or SpecialType.System_ValueType) })
        {
            Error(use, $"'{type.Name}' inherits another class, which can't be created in the browser.");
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
                    Error(initializer, "A constructor that calls another constructor isn't supported in the browser.");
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
            case Kind.Other when type.IsCancellationToken():
                return "null";
            default:
                Error(location, $"The default value of '{type.ToDisplayString()}' isn't supported in the browser.");
                return "undefined";
        }
    }

    /// <summary>What client/form.js needs to know about the type of a field. Forms.cs does the same on the server.</summary>
    /// <param name="type">The type.</param>
    /// <param name="use">Where the field is made.</param>
    /// <param name="property">What the field is for, or null when it is for all of a row.</param>
    public string FieldType(ITypeSymbol type, IOperation use, IPropertySymbol? property)
    {
        var (kind, value, location) = (type.Kind(), type.NotNull(), use.Syntax.GetLocation());
        var hasSeveral = kind == Kind.List && type.ElementType().Kind() == Kind.File;
        if (kind == Kind.File || hasSeveral)
        {
            // A record has its attributes on the parameter of the constructor.
            var rule = property is null ? null : property.GetAttributes()
                .Concat(property.ContainingType.InstanceConstructors.SelectMany(c => c.Parameters)
                    .Where(p => p.Name == property.Name && SymbolEqualityComparer.Default.Equals(p.Type, property.Type)).SelectMany(p => p.GetAttributes()))
                .FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "Pageside.FileTypesAttribute");
            var accept = rule is null ? "" : $", accept: {Js.String(string.Join(",", rule.ConstructorArguments[0].Values.Select(v => v.Value)))}";
            return Constant($"{{ input: {{ type: \"file\"{(hasSeveral ? ", multiple: true" : "")}{accept}"
                + $"{(!hasSeveral && type.NullableAnnotation == NullableAnnotation.NotAnnotated ? ", required: true" : "")} }} }}");
        }

        var (input, format) = kind switch
        {
            // One that can be null has three choices, for radio buttons or a select.
            Kind.Bool => (type.IsNullable() ? null : "checkbox", (string?)null),
            Kind.Integer or Kind.Long or Kind.Double or Kind.Float or Kind.Decimal => ("number", null),
            Kind.DateOnly => ("date", "yyyy-MM-dd"),
            Kind.TimeOnly => ("time", "HH:mm:ss"),
            Kind.DateTime => ("datetime-local", "yyyy-MM-ddTHH:mm:ss"),
            _ => ((string?)null, (string?)null),
        };
        if (input is null && kind is not (Kind.String or Kind.Guid or Kind.Enum or Kind.Bool))
        {
            Error(use, $"A field can't have the type '{type.ToDisplayString()}'.");
            return "undefined";
        }

        var canBeNull = type.IsNullable() || type is { IsReferenceType: true, NullableAnnotation: NullableAnnotation.Annotated };
        List<string> attributes = [], parts = [];
        if (input is not null)
        {
            attributes.Add($"type: {Js.String(input)}");
        }

        if (kind is Kind.Double or Kind.Float or Kind.Decimal or Kind.TimeOnly or Kind.DateTime)
        {
            attributes.Add("step: \"any\"");
        }

        if (!canBeNull && kind is not (Kind.String or Kind.Bool))
        {
            attributes.Add("required: true");
        }

        if (attributes.Count > 0)
        {
            parts.Add($"input: {{ {string.Join(", ", attributes)} }}");
        }

        if (canBeNull)
        {
            parts.Add("empty: null");
        }

        if (kind == Kind.Bool && type.IsNullable())
        {
            parts.Add("read: x => x === \"true\", write: String");
        }

        if (kind is not (Kind.String or Kind.Bool))
        {
            var names = value.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue)
                .Select(f => $"{Js.String(f.Name)}: {Convert.ToString(f.ConstantValue, CultureInfo.InvariantCulture)}");
            parts.Add($"read: {(kind == Kind.Enum ? $"$http.enumeration({{ {string.Join(", ", names)} }})" : Json.Reader(value, use))}");
            parts.Add($"write: x => {Text("x", value, location, format, ", net.invariant")}{(kind is Kind.TimeOnly or Kind.DateTime ? ".replace(/:00$/, \"\")" : "")}");
            parts.Add($"otherwise: {(canBeNull ? "null" : Default(value, location))}");
        }

        return Constant(parts.Count == 0 ? "{}" : $"{{ {string.Join(", ", parts)} }}");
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
                Error(location, $"'{type.ToDisplayString()}' can't be sorted in the browser.");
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
                    Error(location, $"'{type.Name}' is in another project, so the browser can't tell if two of them are the same.");
                }

                return Name(type, type.Name, "$equals", name =>
                {
                    var members = type.Data().ToList();
                    members.ForEach(Use);
                    var same = string.Concat(members.Select(m => " && " + Same($"a.{m.Name}", $"b.{m.Name}", m.TypeOf(), location)));
                    Emit($"function {name}(a, b) {{\n  return a === b || (a != null && b != null{same});\n}}\n");
                });
            case Kind.List or Kind.Map or Kind.Set or Kind.View or Kind.File or Kind.Object when type.IsReferenceType:
                return "net.equals";
            default:
                Error(location, $"The browser can't tell if two '{type.ToDisplayString()}' are the same.");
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
        if (kind.IsPlain() || kind is Kind.Double or Kind.Float or Kind.File || (kind == Kind.Object && type.IsReferenceType && !type.IsRecord && !type.IsAnonymousType))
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
                Error(location, $"'{type.ToDisplayString()}' can't be a key in the browser.");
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
                    Error(location, $"The browser can't make text of '{type.ToDisplayString()}'. Make it a string first.");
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

        Error(location, $"The format \"{format}\" isn't supported for '{type.ToDisplayString()}' in the browser.");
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
            Error(location, $"The browser can't make text of '{type.Name}', since it can have several values at once.");
        }

        var names = type.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue)
            .GroupBy(f => f.ConstantValue).Select(g => $"{Js.String(Convert.ToString(g.Key, CultureInfo.InvariantCulture))}: {Js.String(g.First().Name)}");
        return $"({Constant($"{{ {string.Join(", ", names)} }}")}[{value}] ?? net.integerText({value}))";
    }
}
