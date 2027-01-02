using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Pageside.CSharp.Generator;

/// <summary>
/// Sends a view model to the browser: C# that writes it as JSON, and JavaScript that makes the values of it that
/// client/dotnet.js describes. Only the properties that the page reads are sent.
/// </summary>
internal sealed class ModelJson(Translator translator, HashSet<ISymbol> used)
{
    public static readonly SymbolDisplayFormat FullName = SymbolDisplayFormat.FullyQualifiedFormat
        .WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers | SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    private readonly Dictionary<ITypeSymbol, string?> _readers = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ITypeSymbol, string> _writers = new(SymbolEqualityComparer.Default);
    private readonly StringBuilder _output = new();

    /// <summary>A function that makes a value of what JSON.parse gives, or null when it already is right.</summary>
    public string? Reader(ITypeSymbol type)
    {
        if (type.IsNullable())
        {
            return Reader(type.NotNull()) is { } read ? $"(x => net.maybe(x, {read}))" : null;
        }

        switch (type.Kind())
        {
            case Kind.Long or Kind.DateTime or Kind.TimeOnly or Kind.TimeSpan:
                return "BigInt";
            case Kind.Double or Kind.Float:
                return "Number";
            case Kind.Decimal:
                return "net.decimal";
            case Kind.DateTimeOffset:
                return "(x => [BigInt(x[0]), x[1]])";
            case Kind.List:
                return Reader(type.ElementType()) is { } item ? $"(x => net.maybe(x, x => x.map(x => {item}(x))))" : null;
            case Kind.Set:
                CheckKey(((INamedTypeSymbol)type).TypeArguments[0], type);
                return Reader(type.ElementType()) is { } member ? $"(x => net.maybe(x, x => new Set(x.map(x => {member}(x)))))" : "(x => net.maybe(x, x => new Set(x)))";
            case Kind.Map:
                CheckKey(((INamedTypeSymbol)type).TypeArguments[0], type);
                return $"(x => net.maybe(x, x => new Map({(Parts(type) is { } pair ? $"x.map({pair})" : "x")})))";
            case Kind.Tuple or Kind.Pair:
                return Parts(type) is { } parts ? $"({parts})" : null;
            case Kind.Object:
                return ObjectReader(type);
            default:
                return null;
        }
    }

    private void CheckKey(ITypeSymbol key, ITypeSymbol type)
    {
        if (translator.Key(key, type.Locations[0]) is not null)
        {
            translator.Error(type.Locations[0], $"'{key.ToDisplayString()}' can't be a key in the browser.");
        }
    }

    private string? Parts(ITypeSymbol type)
    {
        var readers = ((INamedTypeSymbol)type).TypeArguments.Select(Reader).ToList();
        return readers.All(r => r is null) ? null : $"x => [{string.Join(", ", readers.Select((r, i) => r is null ? $"x[{i}]" : $"{r}(x[{i}])"))}]";
    }

    private string? ObjectReader(ITypeSymbol type)
    {
        if (_readers.TryGetValue(type, out var name))
        {
            return name;
        }

        // A type can have itself in it. Then it gets a function, whether or not it needs one.
        name = $"read${_readers.Count}";
        _readers[type] = name;
        var members = Members(type).Select(m => (m.Name, Read: Reader(m.TypeOf()))).Where(m => m.Read is not null).ToList();
        if (members.Count == 0)
        {
            return _readers[type] = null;
        }

        translator.Emit($"function {name}(x) {{\n  if (x == null) return null;\n"
            + string.Concat(members.Select(m => $"  x.{m.Name} = {m.Read}(x.{m.Name});\n")) + "  return x;\n}\n");
        return name;
    }

    /// <summary>What the page uses of an object.</summary>
    private IEnumerable<ISymbol> Members(ITypeSymbol type)
    {
        var types = new List<ITypeSymbol>();
        for (var current = type; current is not null; current = current.BaseType)
        {
            types.Add(current);
        }

        if (type.TypeKind == TypeKind.Interface)
        {
            types.AddRange(type.AllInterfaces);
        }

        return types.SelectMany(t => t.GetMembers())
            .Where(m => !m.IsStatic && m is IPropertySymbol { IsIndexer: false } or IFieldSymbol { IsImplicitlyDeclared: false })
            .Where(m => IsUsed(m, type))
            .GroupBy(m => m.Name).Select(g => g.First());
    }

    private bool IsUsed(ISymbol member, ITypeSymbol type)
    {
        for (var current = member as IPropertySymbol; current is not null; current = current.OverriddenProperty)
        {
            if (used.Contains(current.OriginalDefinition))
            {
                return true;
            }
        }

        return used.Contains(member.OriginalDefinition)
            || type.AllInterfaces.SelectMany(i => i.GetMembers(member.Name)).Any(m =>
                used.Contains(m.OriginalDefinition) && SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(m), member));
    }

    /// <summary>The methods in C# that the rest needs.</summary>
    public string Methods => _output.ToString();

    /// <summary>C# that writes a value.</summary>
    /// <param name="use">Where to tell that it can't be done, if not at the type itself.</param>
    public string Write(ITypeSymbol type, string value, Location? use = null)
    {
        if (type.IsNullable())
        {
            // What a condition declares can be seen after it too, so each needs its own name.
            var name = $"v{_names++}";
            return $"if ({value} is {{ }} {name}) {{ {Write(type.NotNull(), name, use)} }} else {{ json.WriteNullValue(); }}";
        }

        switch (type.Kind())
        {
            // A signal and such.
            case Kind.Object when type.ContainingNamespace.ToDisplayString() == "Pageside.CSharp":
                goto default;
            case Kind.Bool: return $"json.WriteBooleanValue({value});";
            case Kind.String: return $"json.WriteStringValue({value});";
            case Kind.Char or Kind.Guid: return $"json.WriteStringValue({value}.ToString());";
            case Kind.Integer: return $"json.WriteNumberValue({value});";
            case Kind.Enum: return $"json.WriteNumberValue(({((INamedTypeSymbol)type).EnumUnderlyingType!.ToDisplayString()}){value});";
            case Kind.DateOnly: return $"json.WriteNumberValue({value}.DayNumber);";
            case Kind.Long or Kind.Decimal or Kind.Double or Kind.Float:
                return $"json.WriteStringValue({value}.ToString(global::System.Globalization.CultureInfo.InvariantCulture));";
            case Kind.DateTime or Kind.TimeOnly or Kind.TimeSpan:
                return $"json.WriteStringValue({value}.Ticks.ToString(global::System.Globalization.CultureInfo.InvariantCulture));";
            case Kind.List or Kind.Map or Kind.Set or Kind.Tuple or Kind.Pair or Kind.Object:
                return $"{Method(type)}(json, {value});";
            // A file only goes from the browser. What a form begins with can have a place for one, with nothing there yet.
            case Kind.File: return "json.WriteNullValue();";
            default:
                translator.Error(use ?? type.Locations.FirstOrDefault() ?? Location.None, $"'{type.ToDisplayString()}' can't be sent to the browser.");
                return "";
        }
    }

    private int _names;

    private string Method(ITypeSymbol type)
    {
        if (_writers.TryGetValue(type, out var name))
        {
            return name;
        }

        _writers[type] = name = $"Write{_writers.Count}";
        var body = new StringBuilder();
        if (type.IsReferenceType)
        {
            body.Append("    if (value is null) { json.WriteNullValue(); return; }\n");
        }

        if (type.Kind() == Kind.Object)
        {
            body.Append("    json.WriteStartObject();\n");
            foreach (var member in Members(type))
            {
                body.Append($"    json.WritePropertyName({SymbolDisplay.FormatLiteral(member.Name, true)}); {Write(member.TypeOf(), $"value.@{member.Name}")}\n");
            }

            body.Append("    json.WriteEndObject();\n");
        }
        else if (type.Kind() is Kind.Tuple or Kind.Pair)
        {
            var parts = ((INamedTypeSymbol)type).TypeArguments;
            body.Append("    json.WriteStartArray();\n");
            for (var i = 0; i < parts.Length; i++)
            {
                var part = type.Kind() == Kind.Pair ? i == 0 ? "Key" : "Value" : ((INamedTypeSymbol)type).TupleElements[i].Name;
                body.Append($"    {Write(parts[i], $"value.@{part}")}\n");
            }

            body.Append("    json.WriteEndArray();\n");
        }
        else
        {
            var item = type.Kind() == Kind.Map
                ? "json.WriteStartArray(); " + string.Concat(((INamedTypeSymbol)type).TypeArguments.Select((t, i) => Write(t, i == 0 ? "item.Key" : "item.Value") + " "))
                    + "json.WriteEndArray();"
                : Write(type.ElementType(), "item");
            body.Append($"    json.WriteStartArray();\n    foreach (var item in value) {{ {item} }}\n    json.WriteEndArray();\n");
        }

        _output.Append($"\nprivate static void {name}(global::System.Text.Json.Utf8JsonWriter json, {type.ToDisplayString(FullName)}{(type.IsReferenceType ? "?" : "")} value)\n{{\n{body}}}\n");
        return name;
    }
}
