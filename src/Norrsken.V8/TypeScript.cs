using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;

namespace Norrsken;

/// <summary>
/// Writes TypeScript types for view models. They describe the JSON that the app's own settings give, so names, enums
/// and what is left out come out as the page gets them.
/// </summary>
internal sealed partial class TypeScript
{
    private static readonly HashSet<Type> s_strings =
    [
        typeof(string), typeof(char), typeof(Guid), typeof(DateTime), typeof(DateTimeOffset), typeof(DateOnly), typeof(TimeOnly),
        typeof(TimeSpan), typeof(Uri), typeof(Version), typeof(byte[]), typeof(Memory<byte>), typeof(ReadOnlyMemory<byte>),
    ];

    private static readonly HashSet<Type> s_numbers =
    [
        typeof(byte), typeof(sbyte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong),
        typeof(Int128), typeof(UInt128), typeof(Half), typeof(float), typeof(double), typeof(decimal),
    ];

    private readonly JsonSerializerOptions _options;
    private readonly NullabilityInfoContext _nullability = new();
    private readonly Dictionary<Type, string> _names = [];
    private readonly Queue<Type> _undeclared = [];
    private readonly StringBuilder _output = new();

    private TypeScript(JsonSerializerOptions options) => _options = options;

    /// <summary>Returns a module with a type for each view model and for what is in them.</summary>
    public static string Module(IEnumerable<Type> models, JsonSerializerOptions options)
    {
        var types = new TypeScript(options);
        foreach (var model in models)
        {
            types.Name(model);
        }

        while (types._undeclared.TryDequeue(out var type))
        {
            types.Declare(type);
        }

        return $"// Made from the view models in C# when the app runs in Development. Changes in this file are lost.\n{types._output}";
    }

    private void Declare(Type type)
    {
        _output.Append($"\nexport type {_names[type]} =");
        if (type.IsEnum)
        {
            _output.Append($" {Enum(type, _options)}\n");
            return;
        }

        var info = _options.GetTypeInfo(type);
        if (info.PolymorphismOptions is not { DerivedTypes.Count: > 0 } polymorphism)
        {
            _output.Append($" {Properties(info)}\n");
            return;
        }

        foreach (var derived in polymorphism.DerivedTypes)
        {
            var properties = derived.DerivedType == type ? Properties(info) : Name(derived.DerivedType);
            var name = derived.TypeDiscriminator is { } value
                ? $"{{ {Key(polymorphism.TypeDiscriminatorPropertyName)}: {Literal(JsonSerializer.SerializeToElement(value))} }} & "
                : "";
            _output.Append($"\n  | {name}{properties}");
        }

        _output.Append('\n');
    }

    private string Properties(JsonTypeInfo type)
    {
        var lines = new StringBuilder();
        foreach (var property in type.Properties.Where(p => p.Get is not null))
        {
            if (property.IsExtensionData)
            {
                lines.Append("  [name: string]: unknown\n");
                continue;
            }

            var nullability = property.AttributeProvider switch
            {
                PropertyInfo p => _nullability.Create(p),
                FieldInfo f => _nullability.Create(f),
                _ => null,
            };
            var isPlain = IsPlainGeneric(property.AttributeProvider as MemberInfo);
            var isNullable = property.IsGetNullable && !(isPlain && !IsNullableValue(property.PropertyType));
            var isOptional = (property.AttributeProvider?.GetCustomAttributes(typeof(JsonIgnoreAttribute), true) is [JsonIgnoreAttribute ignore, ..]
                ? ignore.Condition
                : _options.DefaultIgnoreCondition) switch
            {
                JsonIgnoreCondition.WhenWritingNull => isNullable,
                JsonIgnoreCondition.WhenWritingDefault => true,
                _ => false,
            };
            var value = property.CustomConverter is { } converter
                ? Converted(property.PropertyType, converter)
                : Reference(property.PropertyType, isPlain ? null : nullability, isPlain, property.NumberHandling ?? type.NumberHandling ?? _options.NumberHandling);
            lines.Append($"  {Key(property.Name)}{(isOptional ? "?" : "")}: {value}{(isNullable && !isOptional && value != "unknown" ? " | null" : "")}\n");
        }

        return lines.Length == 0 ? "{}" : $"{{\n{lines}}}";
    }

    /// <summary>
    /// Whether the type of a property has a type parameter in it and no question mark. .NET then says that it can be null,
    /// because the type argument could be. That would put null in every list of a <c>Paged&lt;T&gt;</c>.
    /// </summary>
    private static bool IsPlainGeneric(MemberInfo? member)
    {
        if (member?.DeclaringType is not { IsGenericType: true } type
            || type.GetGenericTypeDefinition().GetMemberWithSameMetadataDefinitionAs(member) is not { } definition
            || !(definition is PropertyInfo p ? p.PropertyType : ((FieldInfo)definition).FieldType).ContainsGenericParameters)
        {
            return false;
        }

        // The compiler writes a 2 for each question mark: on the property, or on what it is in when all of that is the same.
        var flags = Flags(definition, "NullableAttribute");
        for (var place = definition.DeclaringType; place is not null && flags.Count == 0; place = place.DeclaringType)
        {
            flags = Flags(place, "NullableContextAttribute");
        }

        return flags.Count > 0 && !flags.Contains(2);

        static List<byte> Flags(MemberInfo place, string attribute) => place.CustomAttributes
            .Where(a => a.AttributeType.FullName == $"System.Runtime.CompilerServices.{attribute}")
            .SelectMany(a => a.ConstructorArguments[0].Value is byte flag
                ? [flag]
                : ((IEnumerable<CustomAttributeTypedArgument>)a.ConstructorArguments[0].Value!).Select(v => (byte)v.Value!))
            .ToList();
    }

    private static bool IsNullableValue(Type type) => Nullable.GetUnderlyingType(type) is not null;

    /// <summary>The type of a value that isn't null.</summary>
    /// <param name="type">The type in .NET.</param>
    /// <param name="nullability">What can be null in it.</param>
    /// <param name="isPlain">Whether nothing in it can be null, apart from nullable value types.</param>
    /// <param name="numbers">How numbers are written.</param>
    private string Reference(Type type, NullabilityInfo? nullability, bool isPlain, JsonNumberHandling numbers)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsEnum)
        {
            return Name(type);
        }

        var info = _options.GetTypeInfo(type);
        if (info.Kind == JsonTypeInfoKind.None && info.Converter.GetType().Assembly != typeof(JsonSerializer).Assembly)
        {
            // Only the app's own converter knows.
            return "unknown";
        }

        switch (info.Kind)
        {
            case JsonTypeInfoKind.Object:
                return Name(type);
            case JsonTypeInfoKind.Enumerable:
                var item = Item(nullability?.ElementType ?? nullability?.GenericTypeArguments.FirstOrDefault());
                return item.Contains(' ') ? $"({item})[]" : $"{item}[]";
            case JsonTypeInfoKind.Dictionary:
                return $"Record<string, {Item(nullability?.GenericTypeArguments.LastOrDefault())}>";
            default:
                return s_strings.Contains(type) || s_numbers.Contains(type) && numbers.HasFlag(JsonNumberHandling.WriteAsString) ? "string"
                    : s_numbers.Contains(type) ? "number"
                    : type == typeof(bool) ? "boolean"
                    : "unknown";
        }

        string Item(NullabilityInfo? itemNullability)
        {
            var item = info.ElementType!;
            var isNullable = item.IsValueType ? IsNullableValue(item) : !isPlain && itemNullability?.ReadState != NullabilityState.NotNull;
            var reference = Reference(item, itemNullability, isPlain, numbers);
            return isNullable && reference != "unknown" ? $"{reference} | null" : reference;
        }
    }

    private string Converted(Type type, JsonConverter converter)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (!type.IsEnum)
        {
            return "unknown";
        }

        var options = new JsonSerializerOptions(_options);
        options.Converters.Insert(0, converter);
        return Enum(type, options);
    }

    private static string Enum(Type type, JsonSerializerOptions options)
    {
        var values = System.Enum.GetValuesAsUnderlyingType(type).Cast<object>()
            .Select(v => JsonSerializer.SerializeToElement(System.Enum.ToObject(type, v), type, options)).ToList();
        return values.Any(v => v.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) ? "unknown"
            : values.Count > 0 && !type.IsDefined(typeof(FlagsAttribute)) ? string.Join(" | ", values.Select(Literal).Distinct())
            : values.Any(v => v.ValueKind == JsonValueKind.String) ? "string"
            : "number";
    }

    /// <summary>The name of a type, which is declared later if it hasn't been.</summary>
    private string Name(Type type)
    {
        if (_names.TryGetValue(type, out var name))
        {
            return name;
        }

        // Types with the same name in different places also get the name of the place.
        name = ShortName(type);
        foreach (var part in $"{type.DeclaringType?.FullName ?? type.Namespace}".Split('.', '+').Reverse())
        {
            if (!_names.ContainsValue(name))
            {
                break;
            }

            name = part + name;
        }

        _names[type] = name;
        _undeclared.Enqueue(type);
        return name;
    }

    private static string ShortName(Type type) =>
        type.IsArray ? $"{ShortName(type.GetElementType()!)}Array"
        : type.IsGenericType ? $"{type.Name[..type.Name.IndexOf('`')]}Of{string.Join("And", type.GetGenericArguments().Select(ShortName))}"
        : type.Name;

    private static string Key(string name) => Identifier().IsMatch(name) ? name : Text(name);

    private static string Literal(JsonElement value) => value.ValueKind == JsonValueKind.String ? Text(value.GetString()!) : value.GetRawText();

    private static string Text(string text) => $"'{text.Replace("\\", "\\\\").Replace("'", "\\'").Replace("\n", "\\n").Replace("\r", "\\r")}'";

    [GeneratedRegex(@"^[\p{L}_$][\p{L}\p{Nd}_$]*$")]
    private static partial Regex Identifier();
}
