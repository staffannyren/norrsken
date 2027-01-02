using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Http;

namespace Pageside;

/// <summary>How large a file can be, for an <see cref="IFormFile"/> or a list of them. In a list it is about each of them.</summary>
/// <remarks>
/// The server has the whole file when it checks this. A request can't be larger than 30 MB as long as the app doesn't say anything else,
/// with <c>[RequestSizeLimit]</c> on the method.
/// </remarks>
/// <param name="bytes">The most bytes that are allowed.</param>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class MaxFileSizeAttribute(long bytes) : ValidationAttribute("{0} can be at most {1}.")
{
    /// <summary>The most bytes that are allowed.</summary>
    public long Bytes { get; } = bytes;

    /// <inheritdoc />
    public override bool IsValid(object? value) => FileRules.In(value, this).All(file => file.Length <= Bytes);

    /// <summary>The message. In it, <c>{0}</c> is the name of the property and <c>{1}</c> is the size, such as 5 MB.</summary>
    public override string FormatErrorMessage(string name) => string.Format(CultureInfo.CurrentCulture, ErrorMessageString, name,
        Bytes >= 1_000_000 ? $"{Bytes / 1e6:0.#} MB" : $"{Bytes / 1e3:0.#} kB");
}

/// <summary>
/// Which types of files are allowed, for an <see cref="IFormFile"/> or a list of them. They are also what the browser lets the user
/// choose between in a form in C#.
/// </summary>
/// <remarks>
/// The type and the name of a file are what the browser says that they are, and anyone can send something else. Look at what is in the
/// file when it matters.
/// </remarks>
/// <param name="types">As in <c>accept</c> in HTML: the end of a name, such as <c>.pdf</c>, or a type, such as <c>image/*</c>.</param>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class FileTypesAttribute(params string[] types) : ValidationAttribute("{0} must be one of these types: {1}.")
{
    /// <summary>The types that are allowed.</summary>
    public IReadOnlyList<string> Types { get; } = types;

    /// <inheritdoc />
    public override bool IsValid(object? value) => FileRules.In(value, this).All(file => Types.Any(type => Is(file, type)));

    /// <summary>The message. In it, <c>{0}</c> is the name of the property and <c>{1}</c> is the types.</summary>
    public override string FormatErrorMessage(string name) =>
        string.Format(CultureInfo.CurrentCulture, ErrorMessageString, name, string.Join(", ", Types));

    private static bool Is(IFormFile file, string type)
    {
        if (type.StartsWith('.'))
        {
            return file.FileName.EndsWith(type, StringComparison.OrdinalIgnoreCase);
        }

        // There can be more after the type, such as the encoding of a text.
        var own = (file.ContentType ?? "").Split(';')[0].Trim();
        return type.EndsWith("/*") ? own.StartsWith(type[..^1], StringComparison.OrdinalIgnoreCase) : own.Equals(type, StringComparison.OrdinalIgnoreCase);
    }
}

internal static class FileRules
{
    /// <summary>The files in a value that has a rule.</summary>
    public static IEnumerable<IFormFile> In(object? value, ValidationAttribute rule) => value switch
    {
        null => [],
        IFormFile file => [file],
        IEnumerable<IFormFile?> files => files.OfType<IFormFile>(),
        _ => throw new InvalidOperationException($"[{rule.GetType().Name.Replace("Attribute", "")}] is for an IFormFile or a list of them, and not for {value.GetType().Name}."),
    };
}
