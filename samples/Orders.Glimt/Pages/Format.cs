using System.Globalization;
using Metano.Annotations;

namespace Orders.Pages;

/// <summary>Dates and amounts in Swedish. The server runs the C#, and the browser runs the JavaScript.</summary>
[Ignore]
public static class Format
{
    [Emit("$0.toLocaleString('sv', { dateStyle: 'long' })")]
    public static string InWords(this DateOnly date) => date.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("sv"));

    [Emit("$0.toFixed(2).replace('.', ',')")]
    public static string AsAmount(this decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');
}
