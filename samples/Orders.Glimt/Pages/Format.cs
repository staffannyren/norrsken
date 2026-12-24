using Metano.Annotations;

namespace Orders.Pages;

/// <summary>JavaScript for what C# can't express in the browser, here dates and amounts in Swedish.</summary>
[Ignore]
public static class Format
{
    [Emit("$0.toLocaleString('sv', { dateStyle: 'long' })")]
    public static string InWords(this DateOnly date) => throw null!;

    [Emit("$0.toFixed(2).replace('.', ',')")]
    public static string AsAmount(this decimal amount) => throw null!;
}
