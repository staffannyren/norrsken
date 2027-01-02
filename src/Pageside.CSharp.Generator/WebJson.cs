using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Pageside.CSharp.Generator;

/// <summary>
/// JavaScript that reads and writes ordinary JSON, as System.Text.Json does with its settings for the web. What the server
/// sends to its own pages is not like this, see <see cref="ModelJson"/>. The functions are in client/http.js.
/// </summary>
internal sealed class WebJson(Translator translator)
{
    private readonly Dictionary<ITypeSymbol, string> _readers = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ITypeSymbol, string> _writers = new(SymbolEqualityComparer.Default);

    /// <summary>A function that makes a value of what is in the JSON, where the numbers are still text.</summary>
    public string Reader(ITypeSymbol type, IOperation use)
    {
        if (type.IsNullable())
        {
            return $"(x => net.maybe(x, {Reader(type.NotNull(), use)}))";
        }

        switch (type.Kind())
        {
            case Kind.Bool: return "$http.readBool";
            case Kind.String: return "$http.readString";
            case Kind.Char: return "$http.readChar";
            case Kind.Guid: return "$http.readGuid";
            case Kind.Double: return "$http.readDouble";
            case Kind.Float: return "(x => Math.fround($http.readDouble(x)))";
            case Kind.Decimal: return "$http.readDecimal";
            case Kind.DateOnly: return "$http.readDate";
            case Kind.TimeOnly: return "$http.readTime";
            case Kind.TimeSpan: return "$http.readSpan";
            case Kind.DateTime: return "$http.readDateTime";
            case Kind.DateTimeOffset: return "$http.readDateTimeOffset";
            case Kind.Integer or Kind.Long:
                var (low, high) = FunctionTranslator.Limits(type);
                return translator.Constant($"$http.integer({low}, {high})");
            case Kind.Enum when Converter(type) is null or "JsonStringEnumConverter":
                return translator.Constant($"$http.enumeration({{ {string.Join(", ", EnumNames(type).Select(n => $"{Js.String(n.Name)}: {n.Value}"))} }})");
            case Kind.List when !IsBytes(type):
                return $"$http.list({Reader(type.ElementType(), use)})";
            case Kind.Set when translator.Key(type.ElementType(), use.Syntax.GetLocation()) is null:
                return $"$http.set({Reader(type.ElementType(), use)})";
            case Kind.Map when Key(type) is Kind.String or Kind.Guid or Kind.Integer or Kind.Long:
                var parts = ((INamedTypeSymbol)type).TypeArguments;
                return $"$http.map({Reader(parts[0], use)}, {Reader(parts[1], use)})";
            case Kind.Object when Converter(type) is null && type is INamedTypeSymbol { IsAbstract: false, TypeKind: not TypeKind.Interface } known:
                return ObjectReader(known, use);
            default:
                translator.Error(use, $"'{type.ToDisplayString()}' can't be read from JSON in the browser.");
                return "undefined";
        }
    }

    /// <summary>A function that makes JSON of a value.</summary>
    public string Writer(ITypeSymbol type, IOperation use)
    {
        if (type.IsNullable())
        {
            return $"(x => x == null ? \"null\" : {Writer(type.NotNull(), use)}(x))";
        }

        switch (type.Kind())
        {
            case Kind.Bool or Kind.Integer or Kind.Long: return "String";
            case Kind.String or Kind.Char or Kind.Guid: return "$http.writeString";
            case Kind.Double: return "$http.writeDouble";
            case Kind.Float: return "$http.writeFloat";
            case Kind.Decimal: return "$http.writeDecimal";
            case Kind.DateOnly: return "$http.writeDate";
            case Kind.TimeOnly or Kind.TimeSpan: return "$http.writeSpan";
            case Kind.DateTime: return "$http.writeDateTime";
            case Kind.DateTimeOffset: return "$http.writeDateTimeOffset";
            // Only what is sent to the app's own server can have files, see Translator.ServerCall.
            case Kind.File: return "$http.writeFile";
            case Kind.Enum when Converter(type) is null: return "String";
            case Kind.Enum when Converter(type) == "JsonStringEnumConverter":
                var names = translator.Constant($"{{ {string.Join(", ", EnumNames(type).GroupBy(n => n.Value).Select(g => $"{Js.String(g.Key)}: {Js.String(g.First().Name)}"))} }}");
                return $"(x => {names}[x] === undefined ? String(x) : $http.writeString({names}[x]))";
            case Kind.List or Kind.Set when !IsBytes(type):
                return $"(x => $http.writeList(x, {Writer(type.ElementType(), use)}))";
            case Kind.Map when Key(type) is Kind.String or Kind.Guid or Kind.Integer or Kind.Long:
                return $"(x => $http.writeMap(x, {Writer(((INamedTypeSymbol)type).TypeArguments[1], use)}))";
            case Kind.Object when Converter(type) is null && !type.IsServer():
                return ObjectWriter(type, use);
            default:
                translator.Error(use, $"'{type.ToDisplayString()}' can't be made into JSON in the browser.");
                return "undefined";
        }
    }

    private static Kind Key(ITypeSymbol type) => ((INamedTypeSymbol)type).TypeArguments[0].Kind();

    /// <summary>Bytes are text in JSON, and not a list.</summary>
    private static bool IsBytes(ITypeSymbol type) => type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Byte };

    private string ObjectReader(INamedTypeSymbol type, IOperation use)
    {
        if (_readers.TryGetValue(type, out var name))
        {
            return name;
        }

        _readers[type] = name = translator.Unique($"{type.Name}$read");
        translator.Define(() =>
        {
            var members = Members(type).ToList();
            var constructor = Constructor(type);
            if (type.DeclaringSyntaxReferences.Length > 0 && constructor is null)
            {
                translator.Error(use, $"'{type.Name}' can't be read from JSON in the browser. It needs one public constructor.");
                return;
            }

            var arguments = new List<string>();
            foreach (var parameter in constructor?.Parameters ?? [])
            {
                var member = members.FirstOrDefault(m => string.Equals(m.Name, parameter.Name, StringComparison.OrdinalIgnoreCase));
                if (member is null)
                {
                    translator.Error(use, $"'{type.Name}' can't be read from JSON in the browser. It has no property for the parameter '{parameter.Name}'.");
                    return;
                }

                members.Remove(member);
                arguments.Add(Member(member, parameter is { HasExplicitDefaultValue: true, ExplicitDefaultValue: { } value }
                    ? new FunctionTranslator(translator, null).Literal(value, parameter.Type.NotNull(), use) : null));
            }

            var body = new StringBuilder();
            if (type.DeclaringSyntaxReferences.Length == 0)
            {
                // Only what is in the JSON can be known about a type from another assembly.
                body.Append($"  return {{ {string.Join(", ", Members(type).Where(m => m.IsData()).Select(m => $"{m.Name}: {Member(m)}"))} }};\n");
            }
            else
            {
                body.Append($"  const self = {translator.Constructor(constructor!, use)}({string.Join(", ", arguments)});\n");
                foreach (var member in members.Where(m => m.IsData() && m.SetMethod is { DeclaredAccessibility: Accessibility.Public }))
                {
                    body.Append($"  self.{member.Name} = {Member(member, $"self.{member.Name}")};\n");
                }

                body.Append("  return self;\n");
            }

            translator.Emit($"function {name}(x) {{\n  if (!$http.isObject(x)) return null;\n{body}}}\n");
        });
        return name;

        string Member(IPropertySymbol member, string? otherwise = null)
        {
            if (Converter(member) is not null)
            {
                translator.Error(use, $"'{type.Name}.{member.Name}' has a JSON converter of its own, which isn't supported in the browser.");
            }

            return $"$http.member(x, {Js.String(JsonName(member))}, {Reader(member.Type, use)}, {otherwise ?? translator.Default(member.Type, use.Syntax.GetLocation())})";
        }
    }

    /// <summary>The constructor that System.Text.Json uses.</summary>
    private static IMethodSymbol? Constructor(INamedTypeSymbol type)
    {
        var all = type.InstanceConstructors.Where(c => c.DeclaredAccessibility == Accessibility.Public).ToList();
        // A struct always has one without parameters, which counts when there is nothing else.
        var withParameters = all.Where(c => c.Parameters.Length > 0).ToList();
        return all.FirstOrDefault(c => Attribute(c, "JsonConstructorAttribute") is not null)
            ?? all.FirstOrDefault(c => c.Parameters.Length == 0)
            ?? (withParameters.Count == 1 ? withParameters[0] : null);
    }

    private string ObjectWriter(ITypeSymbol type, IOperation use)
    {
        if (_writers.TryGetValue(type, out var name))
        {
            return name;
        }

        _writers[type] = name = translator.Unique($"{type.Name}$write");
        translator.Define(() =>
        {
            var members = Members(type).Select(member =>
            {
                string value;
                if (member.IsData())
                {
                    translator.Use(member);
                    value = $"x.{member.Name}";
                }
                else
                {
                    value = $"{translator.Function(member.GetMethod!)}(x)";
                }

                if (Converter(member) is not null)
                {
                    translator.Error(use, $"'{type.Name}.{member.Name}' has a JSON converter of its own, which isn't supported in the browser.");
                }

                return $"{Js.String($"{Js.String(JsonName(member))}:")} + {Writer(member.Type, use)}({value})";
            });
            translator.Emit($"function {name}(x) {{\n  return x == null ? \"null\" : \"{{\" + [{string.Join(", ", members)}].join() + \"}}\";\n}}\n");
        });
        return name;
    }

    /// <summary>The properties that are in the JSON.</summary>
    private static IEnumerable<IPropertySymbol> Members(ITypeSymbol type)
    {
        var names = new HashSet<string>();
        for (var current = type; current is not null && current.SpecialType == SpecialType.None; current = current.BaseType)
        {
            foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
            {
                if (property is { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public, GetMethod.DeclaredAccessibility: Accessibility.Public }
                    && names.Add(property.Name) && !IsIgnored(property))
                {
                    yield return property;
                }
            }
        }
    }

    private static bool IsIgnored(IPropertySymbol property) => Attribute(property, "JsonIgnoreAttribute") is { } ignore
        && ignore.NamedArguments.All(a => a.Key != "Condition" || a.Value.Value is 1);

    private static string JsonName(IPropertySymbol property) =>
        Attribute(property, "JsonPropertyNameAttribute")?.ConstructorArguments[0].Value as string ?? CamelCase(property.Name);

    /// <summary>The same as JsonNamingPolicy.CamelCase, which makes IOStream into ioStream.</summary>
    internal static string CamelCase(string name)
    {
        var letters = name.ToCharArray();
        for (var i = 0; i < letters.Length && char.IsUpper(letters[i]); i++)
        {
            if (i > 0 && i + 1 < letters.Length && !char.IsUpper(letters[i + 1]))
            {
                break;
            }

            letters[i] = char.ToLowerInvariant(letters[i]);
        }

        return new(letters);
    }

    private static IEnumerable<(string Name, string Value)> EnumNames(ITypeSymbol type) => type.GetMembers().OfType<IFieldSymbol>()
        .Where(f => f.HasConstantValue)
        .Select(f => (Attribute(f, "JsonStringEnumMemberNameAttribute")?.ConstructorArguments[0].Value as string ?? f.Name,
            Convert.ToString(f.ConstantValue, System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>The name of a converter that a type or a property has been given.</summary>
    private static string? Converter(ISymbol symbol) =>
        Attribute(symbol, "JsonConverterAttribute") is { } converter ? (converter.ConstructorArguments.FirstOrDefault().Value as ITypeSymbol)?.Name ?? "" : null;

    private static AttributeData? Attribute(ISymbol symbol, string name) => symbol.GetAttributes()
        .FirstOrDefault(a => a.AttributeClass?.Name == name && a.AttributeClass.ContainingNamespace.ToDisplayString() == "System.Text.Json.Serialization");
}
