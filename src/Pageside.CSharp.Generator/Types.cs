using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Pageside.CSharp.Generator;

/// <summary>What a type is in JavaScript. client/dotnet.js tells how each is represented.</summary>
internal enum Kind
{
    Bool, Char, Integer, Long, Double, Float, Decimal, String, Guid, Enum, DateOnly, TimeOnly, DateTime, DateTimeOffset, TimeSpan,
    View, List, Map, Set, Pair, Tuple, File, Object, Other,
}

internal static class Types
{
    public static Kind Kind(this ITypeSymbol type)
    {
        if (type.NotNull() is var inner && !SymbolEqualityComparer.Default.Equals(inner, type))
        {
            return inner.Kind();
        }

        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean: return Generator.Kind.Bool;
            case SpecialType.System_Char: return Generator.Kind.Char;
            case SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16
                or SpecialType.System_Int32 or SpecialType.System_UInt32: return Generator.Kind.Integer;
            case SpecialType.System_Int64 or SpecialType.System_UInt64: return Generator.Kind.Long;
            case SpecialType.System_Double: return Generator.Kind.Double;
            case SpecialType.System_Single: return Generator.Kind.Float;
            case SpecialType.System_Decimal: return Generator.Kind.Decimal;
            case SpecialType.System_String: return Generator.Kind.String;
            case SpecialType.System_DateTime: return Generator.Kind.DateTime;
            case SpecialType.System_Object: return Generator.Kind.Other;
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            return Generator.Kind.Enum;
        }

        if (type is IArrayTypeSymbol array)
        {
            return array.Rank == 1 ? Generator.Kind.List : Generator.Kind.Other;
        }

        if (type.IsTupleType)
        {
            return Generator.Kind.Tuple;
        }

        return type.ContainingNamespace?.ToDisplayString() switch
        {
            "System" => type.Name switch
            {
                "Guid" => Generator.Kind.Guid,
                "DateOnly" => Generator.Kind.DateOnly,
                "TimeOnly" => Generator.Kind.TimeOnly,
                "DateTimeOffset" => Generator.Kind.DateTimeOffset,
                "TimeSpan" => Generator.Kind.TimeSpan,
                "ReadOnlySpan" => Generator.Kind.List,
                _ => Generator.Kind.Other,
            },
            "System.Collections.Generic" => type.Name switch
            {
                "List" or "IList" or "ICollection" or "IReadOnlyList" or "IReadOnlyCollection" or "IEnumerable" => Generator.Kind.List,
                "Dictionary" or "IDictionary" or "IReadOnlyDictionary" => Generator.Kind.Map,
                "HashSet" or "ISet" or "IReadOnlySet" => Generator.Kind.Set,
                "KeyValuePair" => Generator.Kind.Pair,
                _ => Generator.Kind.Other,
            },
            "System.Collections.Immutable" when type.Name is "ImmutableArray" or "ImmutableList" => Generator.Kind.List,
            "Pageside.CSharp" when type.Name == "View" => Generator.Kind.View,
            "Microsoft.AspNetCore.Http" when type.Name == "IFormFile" => Generator.Kind.File,
            var space when space is null || space == "System" || space.StartsWith("System.") => Generator.Kind.Other,
            _ => type.TypeKind is TypeKind.Class or TypeKind.Struct or TypeKind.Interface ? Generator.Kind.Object : Generator.Kind.Other,
        };
    }

    /// <summary>Whether it is a class whose methods run on the server when a page calls them.</summary>
    public static bool IsServer(this ITypeSymbol type) =>
        type.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Pageside.ServerAttribute");

    /// <summary>Whether a page or a component is given it only to use it in the browser. The server has nothing to give.</summary>
    public static bool IsForBrowser(this ITypeSymbol type) =>
        (type.IsServer() && !type.IsAbstract) || type.ToDisplayString() == "System.Net.Http.HttpClient";

    /// <summary>Whether a method is marked to run in the browser too.</summary>
    public static bool IsClient(this ISymbol method) =>
        method.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Pageside.CSharp.ClientAttribute");

    public static bool IsCancellationToken(this ITypeSymbol type) => type.ToDisplayString() == "System.Threading.CancellationToken";

    /// <summary>Whether it is something to wait for.</summary>
    public static bool IsTask(this ITypeSymbol type) =>
        type.Name is "Task" or "ValueTask" && type.ContainingNamespace?.ToDisplayString() == "System.Threading.Tasks";

    /// <summary>The type without the question mark, for a value type that can be null.</summary>
    public static ITypeSymbol NotNull(this ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;

    public static bool IsNullable(this ITypeSymbol type) =>
        type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

    /// <summary>What is in a list, a set or a dictionary.</summary>
    public static ITypeSymbol ElementType(this ITypeSymbol type) => type is IArrayTypeSymbol array
        ? array.ElementType
        : ((INamedTypeSymbol)type).TypeArguments.Last();

    /// <summary>Whether there can be a file in a value, which JSON has no way to write.</summary>
    public static bool HasFiles(this ITypeSymbol type) => HasFiles(type, new(SymbolEqualityComparer.Default));

    private static bool HasFiles(ITypeSymbol type, HashSet<ISymbol> seen) => type.Kind() switch
    {
        Generator.Kind.File => true,
        Generator.Kind.List or Generator.Kind.Set => HasFiles(type.ElementType(), seen),
        Generator.Kind.Map or Generator.Kind.Pair or Generator.Kind.Tuple => ((INamedTypeSymbol)type.NotNull()).TypeArguments.Any(t => HasFiles(t, seen)),
        Generator.Kind.Object => seen.Add(type) && type.NotNull().Data().Any(m => HasFiles(m.TypeOf(), seen)),
        _ => false,
    };

    /// <summary>Whether two values are the same exactly when <c>===</c> says so.</summary>
    public static bool IsPlain(this Kind kind) => kind is Generator.Kind.Bool or Generator.Kind.Char or Generator.Kind.Integer
        or Generator.Kind.Long or Generator.Kind.String or Generator.Kind.Guid or Generator.Kind.Enum or Generator.Kind.DateOnly
        or Generator.Kind.TimeOnly or Generator.Kind.DateTime or Generator.Kind.TimeSpan;

    /// <summary>The properties and fields that hold what an object is made of.</summary>
    public static IEnumerable<ISymbol> Data(this ITypeSymbol type)
    {
        for (var current = type; current is not null && current.SpecialType == SpecialType.None; current = current.BaseType)
        {
            foreach (var member in current.GetMembers().Where(m => !m.IsStatic))
            {
                if (member is IPropertySymbol { IsIndexer: false, Name: not "EqualityContract" } property && property.IsData()
                    || member is IFieldSymbol { IsImplicitlyDeclared: false })
                {
                    yield return member;
                }
            }
        }
    }

    /// <summary>Whether a property only holds a value. One from another assembly is taken to do so.</summary>
    public static bool IsData(this IPropertySymbol property)
    {
        if (property.DeclaringSyntaxReferences.Length == 0)
        {
            return true;
        }

        return property.DeclaringSyntaxReferences[0].GetSyntax() switch
        {
            Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax declaration =>
                declaration.ExpressionBody is null
                && declaration.AccessorList!.Accessors.All(a => a.Body is null && a.ExpressionBody is null),
            _ => true,
        };
    }

    public static ITypeSymbol TypeOf(this ISymbol member) => member is IPropertySymbol property ? property.Type : ((IFieldSymbol)member).Type;
}

internal static class Js
{
    private static readonly HashSet<string> Reserved =
    [
        "arguments", "await", "break", "case", "catch", "class", "const", "continue", "debugger", "default", "delete", "do", "else",
        "enum", "eval", "export", "extends", "false", "finally", "for", "function", "if", "implements", "import", "in", "instanceof",
        "interface", "let", "new", "null", "package", "private", "protected", "public", "return", "static", "super", "switch", "this",
        "throw", "true", "try", "typeof", "undefined", "var", "void", "while", "with", "yield",
        // What the generated code uses.
        "Array", "BigInt", "Infinity", "Map", "Math", "NaN", "Number", "Object", "Set", "String", "net", "self",
    ];

    public static bool IsReserved(string name) => Reserved.Contains(name);

    public static string String(string text)
    {
        var output = new StringBuilder("\"");
        foreach (var c in text)
        {
            output.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                < ' ' or '\u2028' or '\u2029' or (>= '\ud800' and <= '\udfff') or '\ufeff' => $"\\u{(int)c:x4}",
                _ => c,
            });
        }

        return output.Append('"').ToString();
    }

    public static string Number(double value) =>
        double.IsNaN(value) ? "NaN"
        : double.IsPositiveInfinity(value) ? "Infinity"
        : double.IsNegativeInfinity(value) ? "(-Infinity)"
        : value < 0 || (value == 0 && 1 / value < 0) ? $"(-{Number(-value)})"
        : value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Takes away parentheses around all of an expression.</summary>
    public static string Bare(string code)
    {
        if (code.Length == 0 || code[0] != '(' || code[code.Length - 1] != ')')
        {
            return code;
        }

        var depth = 0;
        for (var i = 0; i < code.Length; i++)
        {
            switch (code[i])
            {
                case '"' or '`' or '\'':
                    // Quotes can hold anything. Rather keep the parentheses than look inside.
                    return code;
                case '(':
                    depth++;
                    break;
                case ',' when depth == 1:
                    return code;
                case ')' when --depth == 0 && i < code.Length - 1:
                    return code;
            }
        }

        // An object or a function can't start a statement.
        return code[1] is '{' or 'f' ? code : code.Substring(1, code.Length - 2);
    }
}
