using System.Buffers;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Unicode;

namespace Norrsken.Glimt;

/// <summary>A page in C#, with the JavaScript that it has been translated to. Generated code inherits it.</summary>
/// <param name="name">The page's name, as in <see cref="PageAttribute"/>.</param>
/// <param name="usesDotNet">Whether the JavaScript uses what is in client/dotnet.js.</param>
/// <param name="usesCulture">Whether the JavaScript writes or reads numbers and dates.</param>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class GlimtPage<TModel>(string name, bool usesDotNet, bool usesCulture) : IDotNetPage
{
    private static readonly JsonWriterOptions s_json = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    /// <summary>The JavaScript, without its imports.</summary>
    protected abstract string Script { get; }

    /// <summary>The CSS, or an empty string.</summary>
    protected abstract string Style { get; }

    /// <summary>Makes the page.</summary>
    protected abstract View Page(TModel model);

    /// <summary>Writes what the page uses of the view model.</summary>
    protected abstract void Write(Utf8JsonWriter json, TModel model);

    /// <inheritdoc />
    public string Render(object model, string language) => Server.Document(language, () => Page((TModel)model));

    /// <inheritdoc />
    public string Json(object model)
    {
        var output = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(output, s_json))
        {
            json.WriteStartObject();
            json.WritePropertyName("model");
            Write(json, (TModel)model);
            if (usesCulture)
            {
                json.WritePropertyName("culture");
                CultureJson.Write(json, CultureInfo.CurrentCulture);
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(output.WrittenSpan);
    }

    /// <inheritdoc />
    public IReadOnlyList<PageAsset> Assets()
    {
        var file = name.Replace('/', '.');
        var imports = $"import * as $ from './{Client.Glimt.File}'\n" + (usesDotNet ? $"import * as net from './{Client.DotNet.File}'\n" : "");
        List<PageAsset> assets = [new(file, "js", imports + Script), Client.Glimt];
        if (usesDotNet)
        {
            assets.Add(Client.DotNet);
        }

        if (Style != "")
        {
            assets.Add(new(file, "css", Style));
        }

        return assets;
    }
}

/// <summary>The JavaScript that all pages share.</summary>
internal static partial class Client
{
    public static PageAsset Glimt { get; } = Read("glimt");

    public static PageAsset DotNet { get; } = Read("dotnet");

    private static PageAsset Read(string name)
    {
        using var stream = typeof(Client).Assembly.GetManifestResourceStream($"{name}.js")!;
        // Visitors don't need the comments. None of the files has a string that looks like one.
        return new(name, "js", Comments().Replace(new StreamReader(stream).ReadToEnd(), ""));
    }

    [GeneratedRegex(@"^\s*(//.*|/\*\*[\s\S]*?\*/)?\s*\n|^[ ]+", RegexOptions.Multiline)]
    private static partial Regex Comments();
}

/// <summary>Tells the browser how the server's culture writes numbers and dates, so that both write the same.</summary>
internal static class CultureJson
{
    public static void Write(Utf8JsonWriter json, CultureInfo culture)
    {
        var numbers = culture.NumberFormat;
        json.WriteStartObject();
        json.WriteString("name", culture.Name);
        json.WriteString("minus", numbers.NegativeSign);
        json.WriteString("point", numbers.NumberDecimalSeparator);
        json.WriteString("infinity", numbers.PositiveInfinitySymbol);
        json.WriteString("nan", numbers.NaNSymbol);
        WriteStyle("n", "N0", numbers.NumberDecimalDigits, numbers.NumberDecimalSeparator, numbers.NumberGroupSeparator, numbers.NumberGroupSizes);
        WriteStyle("p", "P0", numbers.PercentDecimalDigits, numbers.PercentDecimalSeparator, numbers.PercentGroupSeparator, numbers.PercentGroupSizes);
        WriteStyle("c", "C0", numbers.CurrencyDecimalDigits, numbers.CurrencyDecimalSeparator, numbers.CurrencyGroupSeparator, numbers.CurrencyGroupSizes);

        var dates = culture.DateTimeFormat;
        json.WriteStartObject("dates");
        if (dates.Calendar is not GregorianCalendar)
        {
            throw new NotSupportedException($"Pages in C# can't use the calendar of the culture '{culture.Name}'.");
        }

        WriteNames("months", dates.MonthNames);
        if (!dates.MonthNames.SequenceEqual(dates.MonthGenitiveNames))
        {
            WriteNames("genitive", dates.MonthGenitiveNames);
        }

        WriteNames("shortMonths", dates.AbbreviatedMonthNames);
        if (!dates.AbbreviatedMonthNames.SequenceEqual(dates.AbbreviatedMonthGenitiveNames))
        {
            WriteNames("shortGenitive", dates.AbbreviatedMonthGenitiveNames);
        }

        WriteNames("days", dates.DayNames);
        WriteNames("shortDays", dates.AbbreviatedDayNames);
        json.WriteString("am", dates.AMDesignator);
        json.WriteString("pm", dates.PMDesignator);
        json.WriteString("date", dates.DateSeparator);
        json.WriteString("time", dates.TimeSeparator);
        json.WriteString("d", dates.ShortDatePattern);
        json.WriteString("D", dates.LongDatePattern);
        json.WriteString("t", dates.ShortTimePattern);
        json.WriteString("T", dates.LongTimePattern);
        json.WriteString("M", dates.MonthDayPattern);
        json.WriteString("Y", dates.YearMonthPattern);
        json.WriteEndObject();
        json.WriteEndObject();

        void WriteStyle(string name, string format, int digits, string point, string group, int[] sizes)
        {
            // Writing a one and looking at what is around it saves the tables of patterns.
            var one = format == "P0" ? 0.01m : 1m;
            json.WriteStartObject(name);
            json.WriteNumber("digits", digits);
            json.WriteString("positive", one.ToString(format, culture).Replace('1', 'n'));
            json.WriteString("negative", (-one).ToString(format, culture).Replace('1', 'n'));
            json.WriteString("point", point);
            json.WriteString("group", group);
            json.WriteStartArray("sizes");
            foreach (var size in sizes)
            {
                json.WriteNumberValue(size);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        void WriteNames(string name, string[] names)
        {
            json.WriteStartArray(name);
            foreach (var text in names)
            {
                json.WriteStringValue(text);
            }

            json.WriteEndArray();
        }
    }
}
