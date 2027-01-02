using System.Globalization;
using System.Text;

namespace Pageside.CSharp.Tests;

/// <summary>Checks that C# does the same as JavaScript in the browser as it does on the server.</summary>
public class TranslatorTests
{
    public static TheoryData<string> Cultures => ["sv-SE", "en-US", "de-DE", ""];

    private const string Types = """
        public enum Status { New, Shipped = 5, Lost }
        public record Item(int Id, string Name, decimal Price) { public string? Note { get; set; } public decimal Double => Price * 2; }
        public record Pair(Item A, Status B);
        public class Counter(int start) { private int _value = start; public int Steps { get; private set; } public int Next() { Steps++; return _value += start; } }
        public class Todo { public string Text { get; set; } = "none"; public bool Done { get; set; } public List<string> Tags { get; } = []; }
        public readonly record struct Point(int X, int Y) { public int Length => X + Y; }
        public class Range { public int Low { get; } public int High { get; } public Range(int a, int b) { Low = Math.Min(a, b); High = Math.Max(a, b); } }

        """;

    /// <summary>Expressions with a value that is made into text.</summary>
    private static readonly string[] s_expressions =
    [
        // Whole numbers.
        "1 + 2 * 3", "7 / 2", "-7 / 2", "-7 % 3", "7 % -3", "int.MaxValue + One", "int.MinValue - One", "int.MaxValue * One * 3", "1 << 33 >> One", "-9 >> 1", "-9 >>> 28",
        "(uint)One - 2", "uint.MaxValue * (uint)One * 2u", "(byte)(One * 300)", "(sbyte)(One * 200)", "(short)(One * 40000)", "(ushort)(-One)", "~One", "One & 3 | 8 ^ 2",
        "(long)int.MaxValue * 1000 * One", "long.MaxValue + One", "(int)(5000000000L * One)", "10L / 3 + 10L % 3", "ulong.MaxValue", "(ulong)One - 2", "-(long)One", "5L << One",
        "One / (One - 1)", "10L * One / (One - 1)", "-One", "- -One", "+One", "Zero * -5", "1_000_000", "0xFF", "checked(One + 1)", "checked(int.MaxValue + One)",
        // Doubles.
        "1.5 + 2", "1 / 3.0", "0.1 + 0.2", "1e15 * One", "1e16", "1e17", "123456789012345680.0", "1.5e300", "1e-5", "0.0001", "0.00012345", "-0.0 * One", "One / 0.0", "-One / 0.0", "0.0 / (One - 1)",
        "100.0", "5.0 % 3", "-5.5 % 3", "(int)3.99", "(int)-3.99", "(long)1e10", "(int)(One * 1e20)", "(double)One / 4", "(1.0f / 3) * One", "0.1f", "(double)(0.1f * One)", "1e10f", "16777216f * One", "1e8f", "1e7f", "123456.789f",
        "Math.Round(2.5)", "Math.Round(3.5)", "Math.Round(-2.5)", "Math.Round(2.5, MidpointRounding.AwayFromZero)", "Math.Round(2.345, 2)", "Math.Floor(-1.5)", "Math.Ceiling(1.2)", "Math.Truncate(-1.7)",
        "Math.Abs(-5)", "Math.Max(2, 3)", "Math.Min(2.5, 1)", "Math.Clamp(15, 0, 10)", "Math.Sqrt(2)", "Math.Sign(-3)", "Math.Max(1.5m, 2)", "Math.Clamp(7m, 1m, 5m)", "Math.Min(3L, 4L)",
        // Decimals.
        "0.1m + 0.2m", "1.10m", "1.10m + 1", "1m / 3", "2m / 3", "10m / 4", "1.00m / 2", "1m / 0.5m", "100m / 0.001m", "1.5m * 1.5m", "1.000m * 1.000m", "5.0m % 3", "-5.5m % 2m", "1m / 7 * 7", "-1.5m", "0.00m", "79228162514264337593543950335m",
        "0.0000000000000000000000000001m / 3", "decimal.Round(1.005m, 2)", "Math.Round(2.5m)", "Math.Round(1.255m, 2)", "Math.Round(1.255m, 2, MidpointRounding.AwayFromZero)", "Math.Round(1.2m, 4)", "Math.Floor(-1.5m)", "Math.Ceiling(1.2m)", "Math.Truncate(-1.7m)",
        "(int)1.99m", "(int)-1.99m", "(long)12345678901.5m", "(decimal)1.1", "(decimal)(1.0 / 3)", "(decimal)One / 8", "(double)1.25m", "1m == 1.00m", "1.5m > 1", "-(1.5m)", "1m / (One - 1)", "Math.Abs(-1.50m)",
        // Formats.
        "1234.5m.ToString(\"N2\")", "1234567.891.ToString(\"N\")", "(-1234.5m).ToString(\"N0\")", "0.5m.ToString(\"F0\")", "1.5m.ToString(\"F0\")", "2.5.ToString(\"F0\")", "2.675.ToString(\"F2\")", "0.125.ToString(\"F2\")", "0.375.ToString(\"F2\")", "42.ToString(\"D5\")", "(-42).ToString(\"D5\")", "255.ToString(\"X\")", "255.ToString(\"x4\")",
        "0.1234m.ToString(\"P1\")", "0.1234.ToString(\"P\")", "(-0.5).ToString(\"P0\")", "1234.5m.ToString(\"C\")", "(-1234.5m).ToString(\"C\")", "1234.5.ToString(\"C0\")", "1234567L.ToString(\"N0\")", "12.ToString(\"F1\")",
        "1234.5m.ToString(\"0.00\")", "1234.5m.ToString(\"#,##0.00\")", "0.5m.ToString(\"#.##\")", "0m.ToString(\"#.##\")", "1234.567.ToString(\"#,##0.##\")", "5.ToString(\"000\")", "2.675.ToString(\"0.00\")", "(-0.001m).ToString(\"0.00\")", "(-0.001).ToString(\"N2\")", "(-0.001m).ToString(\"N2\")", "0.1234m.ToString(\"0.0%\")", "1234.5m.ToString(\"0.00 kr\")", "1234m.ToString(\"#,#\")",
        "5.ToString(\"'No. '0\")", "5.ToString(\"0' #1'\")", "0.5.ToString(\"0.0' %'\")", "0.5m.ToString(\"'0% '0.0\")", "5.ToString(\"0\\n\")",
        "1234.5m.ToString(CultureInfo.InvariantCulture)", "1234.5m.ToString(\"N1\", CultureInfo.InvariantCulture)", "(-5).ToString()", "-5", "(-5).ToString(CultureInfo.InvariantCulture)", "$\"{1234.5m:N1}|{42,5}|{\"a\",-3}|{5:D3}\"", "1e22.ToString(\"N0\")", "double.NaN.ToString(\"N2\")", "12.5.ToString(\"G\")",
        // Text.
        "\"a\" + 1 + 2.5 + 'c' + true + null", "1 + 2 + \"a\"", "Nothing + \"x\"", "\"Hej\".Length", "\"åäö\".ToUpper()", "\"ÅÄÖß\".ToLower()", "\"straße\".ToUpper()", "\"abc\"[1]", "\"abc\"[^1]", "\"abcdef\"[1..3]", "\"abcdef\"[..^2]", "\"abcdef\"[2..]", "\"abc\"[5]",
        "\"abc\".Contains(\"B\", StringComparison.OrdinalIgnoreCase)", "\"abc\".Contains('b')", "\"abc\".StartsWith(\"ab\")", "\"abc\".EndsWith(\"BC\", StringComparison.OrdinalIgnoreCase)", "\"abcabc\".IndexOf(\"c\")", "\"abcabc\".LastIndexOf('c')", "\"abc\".IndexOf('z')",
        "\"a,b,,c\".Split(',').Length", "string.Join(\"|\", \"a, b ,, c\".Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))", "string.Join(\"|\", \"a--b-c\".Split(\"--\"))", "string.Join(\"|\", \"a b\\tc\".Split())", "string.Join(\"|\", \"a,b;c\".Split(',', ';'))", "string.Join(\"|\", \"a,b;c\".Split([',', ';'], StringSplitOptions.None))",
        "\" x \".Trim() + \"|\"", "\"xxaxx\".Trim('x')", "\"xxaxx\".TrimStart('x')", "\"a b \".TrimEnd() + \"|\"", "\"a\".PadLeft(3) + \"b\".PadRight(3, '.') + \"|\"", "\"aXbX\".Replace(\"X\", \"$&\")", "\"a.b\".Replace('.', '-')", "\"abcdef\".Substring(2, 3)", "\"abcdef\".Substring(9)", "\"abcdef\".Remove(1, 2)", "\"abc\".Insert(1, \"--\")",
        "string.IsNullOrEmpty(Nothing)", "string.IsNullOrWhiteSpace(\" \\t\")", "string.Concat(\"a\", Nothing, \"b\")", "new string('x', 3)", "string.Equals(\"a\", \"A\", StringComparison.OrdinalIgnoreCase)", "\"a\" == Nothing", "'a' + 1", "(char)('a' + 1)", "(int)'a'", "'a' < 'b'", "char.IsDigit('5')", "char.IsLetter('å')", "char.ToUpper('å')", "char.IsWhiteSpace(' ')",
        "string.Compare(\"a\", \"B\") < 0", "string.CompareOrdinal(\"a\", \"B\") < 0", "\"å\".CompareTo(\"z\") > 0", "$\"{{x}} {\"`\"} {\"${y}\"} \\\\ \\\" \\n\"", "\"\\u2028\\0é\"", "\"💡a\".Length", "string.Join(\"-\", \"💡\".Select(c => (int)c))", "nameof(Status) + nameof(Item.Price)",
        // Things that may be null.
        "Nothing?.Length", "Nothing?.Length ?? -1", "\"abc\"?.Substring(1).Length", "Nothing ?? \"other\"", "Missing", "Missing + 1", "Missing < 5", "Missing > 5", "Missing == null", "Missing ?? 3", "Missing.HasValue", "Missing.GetValueOrDefault()", "((int?)5).Value", "Missing.Value", "Missing == 0", "Missing != 0", "(int?)5 + 1", "(int?)5 == 5", "(decimal?)1.0m == 1m", "(long?)Missing", "(long?)(int?)7", "-(int?)7",
        // Conditions and patterns.
        "One > 0 ? \"yes\" : \"no\"", "!(One > 0) || One == 1 && true", "true & false | true ^ true", "One is 1 or 2", "One is > 0 and < 5", "One is not 1", "Missing is null", "Missing is not null", "(int?)5 is { } five ? five * 2 : 0", "\"abc\" is { Length: 3 }", "\"abc\" is { Length: var n } ? n : 0", "New(1) is { Id: 1, Name: \"n1\" } it ? it.Name : \"\"", "New(1) is (1, var name, > 5) ? name : \"none\"", "(One, 2) is (1, > 1)", "new[] { 1, 2, 3 } is [1, .., 3]", "\"\" is []", "Missing is > 3",
        "One switch { 0 => \"zero\", 1 => \"one\", _ => \"many\" }", "New(3).Price switch { < 5 => \"cheap\", >= 5 and < 100 when One == 2 => \"no\", var p => $\"{p}\" }", "One switch { 5 => 1, 6 => 2 }", "(One, 2) switch { (1, 3) => \"a\", (1, 2) => \"b\", _ => \"c\" }", "Status.Lost switch { Status.New => 1, Status.Lost => 2, _ => 3 }",
        // Enums, records, tuples and classes.
        "Status.Shipped", "(int)Status.Lost", "(Status)5", "(Status)99", "Status.New == Status.Lost", "Status.Lost > Status.New", "Status.New + 6", "string.Join(\",\", Enum.GetValues<Status>())", "DayOfWeek.Monday",
        "New(1) == New(1)", "New(1) != New(1)", "New(1).Equals(New(2))", "new Pair(New(1), Status.New) == new Pair(New(1), Status.New)", "(New(1) with { Name = \"x\", Note = \"y\" }).Name", "(New(1) with { Note = \"y\" }) == New(1)", "New(2).Double", "(1, \"a\") == (One, \"a\")", "(1, 2) != (1, 3)", "(Id: 1, Name: \"x\").Name", "new { A = 1, B = \"b\" }.B",
        "new Counter(5).Next()", "Twice(new Counter(5))", "new Todo().Text", "new Todo { Text = \"x\", Tags = { \"a\", \"b\" } }.Tags.Count", "new Todo { Done = true }.Done", "new Range(5, 2).Low", "Shared.Count", "Greeting",
        // Lists.
        "Numbers.Sum()", "Numbers.Max() - Numbers.Min()", "Numbers.Average()", "Numbers.Where(n => n > 1).Count()", "string.Join(\",\", Numbers.Select(n => n * 2))", "string.Join(\",\", Numbers.Select((n, i) => n * i))", "string.Join(\", \", Numbers.OrderByDescending(n => n))", "Numbers.First(n => n > 2)", "Numbers.First(n => n > 200)", "Numbers.FirstOrDefault(n => n > 200)", "Numbers.Last()", "Numbers.Single(n => n == 2)", "Numbers.Single()", "Numbers.Any()", "Numbers.All(n => n > 0)", "Numbers.Contains(3)", "new List<int>().Sum()", "new List<int>().Max()", "new List<int>().Average()", "new List<string>().FirstOrDefault()",
        "string.Join(\",\", Numbers.Skip(1).Take(2))", "string.Join(\",\", Numbers.AsEnumerable().Reverse())", "string.Join(\",\", Numbers.Concat([9]).Append(10).Prepend(0))", "string.Join(\",\", new[] { 3, 1, 3 }.Distinct())", "string.Join(\",\", Numbers.Zip([\"a\", \"b\"], (n, s) => n + s))", "string.Join(\",\", Enumerable.Range(1, 5).TakeWhile(n => n < 4).SkipWhile(n => n < 2))", "Numbers.Aggregate((a, b) => a * b)", "Numbers.Aggregate(\"\", (a, b) => a + b)", "string.Join(\",\", Numbers.Chunk(2).Select(c => c.Length))", "string.Join(\",\", new[] { 1, 2 }.SelectMany(n => Enumerable.Repeat(n, n)))", "string.Join(\",\", Numbers.Except([1]).Union([7, 7]).Intersect([7, 2]))",
        "Items.Sum(i => i.Price)", "Items.Max(i => i.Price)", "Items.MinBy(i => i.Price)!.Name", "Items.MaxBy(i => i.Name)!.Name", "Items.Average(i => i.Price)", "Items.Select(i => i.Price).Contains(1.50m)", "string.Join(\",\", Items.OrderBy(i => i.Name).Select(i => i.Name))", "string.Join(\",\", Items.OrderBy(i => i.Name.Length).ThenByDescending(i => i.Price).Select(i => i.Id))", "string.Join(\",\", Items.GroupBy(i => i.Price).Select(g => $\"{g.Key}:{g.Count()}\"))", "string.Join(\",\", Items.GroupBy(i => new { i.Price, i.Name.Length }).Select(g => g.Key.Length + \":\" + g.Count()))", "Items.ToDictionary(i => i.Id)[2].Name", "Items.ToDictionary(i => i.Id, i => i.Name).ContainsKey(9)", "Items.ToDictionary(i => 1).Count", "Items.Select(i => i.Id % 2 == 0).Distinct().Count()", "string.Join(\",\", Items.DistinctBy(i => i.Price).Select(i => i.Id))", "Items.Select(i => (i.Id, i.Name)).First().Name", "string.Join(\",\", from i in Items where i.Id > 1 orderby i.Name descending select i.Name)",
        "new Dictionary<string, int> { [\"a\"] = 1, [\"b\"] = 2 }.Values.Sum()", "new Dictionary<string, int> { { \"a\", 1 } }[\"b\"]", "new Dictionary<int, string> { [1] = \"x\" }.TryGetValue(1, out var found) ? found : \"none\"", "new Dictionary<int, string> { [1] = \"x\" }.GetValueOrDefault(2) ?? \"none\"", "string.Join(\",\", new Dictionary<int, string> { [1] = \"x\" }.Select(p => p.Key + p.Value))", "new HashSet<int> { 1, 1, 2 }.Count", "new HashSet<int>([1, 2]).Contains(2)", "new int[3].Length", "new[] { 1, 2, 3 }[^1]", "string.Join(\",\", new[] { 1, 2, 3 }[1..])", "Numbers[1]", "Numbers[7]", "((int[])[1, 2, .. Numbers]).Length", "Array.IndexOf(new[] { 5, 6 }, 6)",
        // Parsing.
        "int.Parse(\" 42 \")", "int.Parse(\"x\")", "int.TryParse(\"12\", out var number) ? number : -1", "int.TryParse(\"1.5\", out var no)", "int.TryParse(\"99999999999\", out _)", "int.TryParse(Nothing, out _)", "decimal.TryParse(12.5m.ToString(), out var price) ? price : 0", "decimal.TryParse(1234567.5m.ToString(\"N2\"), out var big) ? big : 0", "double.TryParse(\"1e3\", out var thousand) ? thousand : 0", "double.TryParse(\"abc\", out _)",
        "decimal.Parse(\"1234.50\", CultureInfo.InvariantCulture)", "decimal.Parse(\"-1,234.5\", CultureInfo.InvariantCulture)", "decimal.Parse(\"1e3\", CultureInfo.InvariantCulture)", "double.Parse(\"1.5e3\", CultureInfo.InvariantCulture)", "int.Parse(\"-7\", CultureInfo.InvariantCulture)", "long.Parse(\"8\", CultureInfo.CurrentCulture)", "decimal.TryParse(\"0.5\", CultureInfo.InvariantCulture, out var half) ? half : 0", "int.TryParse(\"x\", null, out _)", "decimal.Parse(12.5m.ToString())",
        // Dates.
        "new DateOnly(2026, 12, 25)", "new DateOnly(2026, 2, 30)", "Date.ToString(\"d MMMM yyyy\")", "Date.ToString(\"yyyy-MM-dd\")", "Date.ToString(\"dddd d MMM yy\")", "Date.ToString(\"D\")", "Date.ToString(\"M\")", "Date.ToString(\"Y\")", "Date.ToString(\"MMMM\")", "Date.ToString(\"MM/dd\")", "Date.ToString(\"d/M\")", "Date.ToString(\"ddd\", CultureInfo.InvariantCulture)", "Date.Year + Date.Month + Date.Day", "Date.DayOfWeek", "Date.DayOfYear", "Date.AddDays(10)", "Date.AddMonths(2)", "Date.AddMonths(-11)", "new DateOnly(2024, 2, 29).AddYears(1)", "Date.DayNumber - new DateOnly(2026, 1, 1).DayNumber", "Date < new DateOnly(2027, 1, 1)", "Date == new DateOnly(2026, 12, 25)", "$\"{Date:yyyy}\"", "DateOnly.MinValue", "new DateOnly(1, 1, 1).AddDays(40)", "DateOnly.MaxValue",
        "Time", "Time.ToString(\"g\")", "Time.ToString(\"f\")", "Time.ToString(\"F\")", "Time.ToString(\"T\")", "Time.ToString(\"s\")", "Time.ToString(\"yyyy-MM-dd HH:mm:ss.fff\")", "Time.ToString(\"h:mm tt\")", "Time.ToString(\"'kl.' HH:mm\")", "Time.ToString(\"%d\")", "Time.Hour + Time.Minute", "Time.Date", "Time.TimeOfDay", "Time.AddHours(1.5)", "Time.AddDays(-400)", "Time.AddMonths(3)", "Time - new DateTime(2026, 1, 1)", "(Time - new DateTime(2026, 1, 1)).TotalDays", "(Time - new DateTime(2026, 1, 1)).Days", "Time > new DateTime(2026, 1, 1)", "DateOnly.FromDateTime(Time)", "Time + TimeSpan.FromMinutes(90)", "DateTime.DaysInMonth(2024, 2)", "TimeSpan.FromHours(-30.5)", "new TimeSpan(1, 2, 3)", "TimeSpan.FromSeconds(1.5)", "new TimeOnly(14, 5)", "new TimeOnly(14, 5).ToString(\"HH:mm\")", "Date.ToDateTime(new TimeOnly(8, 30))",
        "Guid.Empty", "true", "One == 1", "'x'",
    ];

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Expressions_give_the_same_in_the_browser(string culture)
    {
        var code = new StringBuilder(Types).AppendLine("""
            public static class Test
            {
                static int One { get; } = 1;
                static int Zero { get; } = 0;
                static readonly string? Nothing = null;
                static readonly int? Missing = null;
                static readonly List<int> Numbers = [1, 2, 3, 4];
                static readonly DateOnly Date = new(2026, 12, 25);
                static readonly DateTime Time = new DateTime(2026, 12, 5, 16, 5, 9).AddMilliseconds(45);
                static readonly List<string> Shared = ["a", "b"];
                static string Greeting => $"Hi {One}";
                static Item New(int id) => new(id, "n" + id, id * 2.5m);
                static readonly Item[] Items = [new(1, "öl", 20m), new(2, "Bröd", 1.5m), new(3, "ärtor", 1.50m), new(4, "zebra", 7m), new(5, "banan", 7m)];
                static int Twice(Counter counter) { counter.Next(); return counter.Next() * 10 + counter.Steps; }
            """);
        for (var i = 0; i < s_expressions.Length; i++)
        {
            code.AppendLine($"    public static string E{i}() => $\"{{({s_expressions[i]})}}\";");
        }

        Same(Translation.Run(code.Append('}').ToString(), CultureInfo.GetCultureInfo(culture)), name => s_expressions[int.Parse(name[1..])]);
    }

    [Fact]
    public void Statements_do_the_same_in_the_browser()
    {
        const string code = Types + """
            public static class Test
            {
                public static string Loops()
                {
                    var text = "";
                    for (int i = 0, j = 10; i < j; i++, j--) { if (i == 2) continue; if (i == 4) break; text += i + j; }
                    foreach (var c in "a💡") text += (int)c + ";";
                    foreach (var (key, value) in new Dictionary<string, int> { ["x"] = 1 }) text += key + value;
                    var n = 3;
                    while (n --> 0) text += n;
                    do { n += 2; } while (n < 5);
                    return text + n;
                }

                public static string Closures()
                {
                    var functions = new List<Func<int>>();
                    foreach (var i in Enumerable.Range(0, 3)) functions.Add(() => i);
                    for (var i = 0; i < 3; i++) functions.Add(() => i);
                    for (var i = 0; i < 3; i++) { var copy = i; functions.Add(() => copy * 10); }
                    return string.Join(",", functions.Select(f => f()));
                }

                public static string Changes()
                {
                    int a = 5, b = a++ + ++a;
                    var list = new List<int> { 1, 2, 3 };
                    list[0] += 5; list[^1]--; list[1]++;
                    var i = 0;
                    list[i++] *= 2;
                    byte small = 250; small += 10;
                    short s = 5; s /= 2;
                    decimal d = 1.5m; d *= 2; d++;
                    long l = 1; l <<= 40; l -= 1;
                    string? t = null; t ??= "x"; t += 1; t += null;
                    int? maybe = 1; maybe += 2; int? none = null; none++;
                    double x = 1; x /= 4;
                    var map = new Dictionary<string, int>(); map["a"] = 1; map["a"] += 4; map["b"] = map["a"]--;
                    var item = new Todo(); item.Tags.Add("a"); item.Text += "!"; var other = item; other.Done = true;
                    (a, b) = (b, a);
                    return $"{a} {b} {string.Join(",", list)} {i} {small} {s} {d} {l} {t} {maybe} {none} {x} {map["a"]} {map["b"]} {item.Tags.Count} {item.Text} {item.Done}";
                }

                public static string Switches()
                {
                    var text = "";
                    foreach (var n in new int?[] { 1, 2, 3, 7, 50, null })
                    {
                        switch (n)
                        {
                            default: text += "d"; break;
                            case 1: case 2: text += "a"; continue;
                            case 3: foreach (var x in "xy") { if (x == 'y') break; text += x; } break;
                            case > 5 and var big when big < 10: text += big; break;
                            case null: return text + "null";
                        }
                        text += ",";
                    }
                    return text;
                }

                public static string Functions()
                {
                    int Factorial(int n) => n <= 1 ? 1 : n * Factorial(n - 1);
                    string Join(string a, string b = "b", params string[] rest) => a + b + rest.Length;
                    Func<int, Func<int, int>> add = a => b => a + b;
                    Action<string> none = _ => { };
                    none("x");
                    return Factorial(10) + Join(b: "1", a: "2") + Join("a", "b", "c", "d") + add(1)(2) + new[] { 1, 2 }.Select(Factorial).Sum() + string.Join("", new[] { "a" }.Select(Add));
                }

                static string Add(string x) => x + "!";

                public static string Order()
                {
                    var log = "";
                    int Log(int n) { log += n; return n; }
                    int Subtract(int a, int b) => a - b;
                    var result = Subtract(b: Log(1), a: Log(2));
                    var numbers = new[] { 1, 2, 3 };
                    numbers[Log(1)] += Log(5);
                    return log + result + string.Join(",", numbers);
                }

                public static string Later()
                {
                    var list = new List<int> { 1, 2 };
                    var query = list.Where(n => n > 1);
                    var first = query.Count();
                    list.Add(3);
                    list.Remove(1);
                    list.Insert(0, 9);
                    list.RemoveAll(n => n == 2);
                    list.AddRange([4, 5]);
                    list.Sort();
                    return first + " " + query.Count() + " " + string.Join(",", list) + list.IndexOf(9) + list.Exists(n => n == 4);
                }

                public static string Errors()
                {
                    var text = "";
                    try { throw new InvalidOperationException("bad"); } catch (Exception e) { text += e.Message; } finally { text += "!"; }
                    try { return text + (text.Length > 0 ? text : throw new ArgumentException("x")); } finally { text = ""; }
                }

                public static string NamedError()
                {
                    var error = new Todo();
                    try { throw new InvalidOperationException("bad"); } catch (Exception e) { error.Text = e.Message; }
                    try { try { throw new InvalidOperationException("worse"); } catch { error.Text += "!"; throw; } }
                    catch (Exception e) { error.Text += e.Message; }
                    return error.Text;
                }

                public static async Task<string> Waiting()
                {
                    var log = "";
                    async Task<int> Double(int n) { await Task.Delay(1); return n * 2; }
                    async Task<int> Logged(int n) { log += n; var twice = await Double(n); log += "-"; return twice; }
                    Func<int, Task<int>> next = async n => await Logged(n) + 1;
                    Func<Task> nothing = async () => { };
                    var sum = 1;
                    sum += await next(2);
                    await nothing();
                    await Task.CompletedTask;
                    _ = Double(0);
                    await Task.Delay(TimeSpan.FromMilliseconds(1.5) + TimeSpan.FromMilliseconds(2));
                    var all = await Task.WhenAll(new[] { 3, 4 }.Select(Double));
                    var both = await Task.WhenAll(Double(5), Task.FromResult(6));
                    var last = await Logged(7) is var x and > 10 ? x : 0;
                    return $"{log} {sum} {string.Join(",", all)} {both[0] + both[1]} {last}";
                }

                public static async Task<string> WaitingForErrors()
                {
                    var text = "";
                    async Task Fail(string message, Task before, int delay = 1)
                    {
                        try { await before; } catch { }
                        await Task.Delay(delay);
                        throw new InvalidOperationException(message);
                    }
                    try { await Fail("one", Task.CompletedTask); text += "never"; } catch (Exception e) { text += e.Message; } finally { text += "!"; }
                    var first = Fail("two", Task.CompletedTask);
                    // The first error in time counts. With a short delay, .NET could hear of the last one first on a busy computer.
                    try { await Task.WhenAll(Fail("three", first, 200), first); } catch (Exception e) { text += e.Message; }
                    return text;
                }

                public static string Patterns()
                {
                    var text = "";
                    foreach (var item in new Item?[] { new(1, "a", 1), new(2, "b", 100) { Note = "n" }, null })
                    {
                        if (item is { Note: { Length: > 0 } note, Price: var price }) text += note + price;
                        else if (item is not null) text += item.Name;
                        else text += "-";
                    }
                    var (id, name, _) = new Item(7, "seven", 1);
                    return text + id + name;
                }

                public static string Structs()
                {
                    var (a, b) = (new Point(1, 2), new Point { X = 1, Y = 2 });
                    var c = a with { X = 5 };
                    return $"{a == b} {a == c} {a.X + c.X} {c.Length}";
                }

                public static string Names()
                {
                    var function = 1; var @class = 2; var arguments = 3; var net = 4; var self = 5;
                    { var x = 1; function += x; } { var x = 2; function += x; }
                    return $"{function}{@class}{arguments}{net}{self}";
                }
            }
            """;

        Same(Translation.Run(code, CultureInfo.InvariantCulture), name => name);
    }

    [Fact]
    public void A_method_can_have_JavaScript_of_its_own()
    {
        var result = Assert.Single(Translation.Run("""
            public static class Test
            {
                [JavaScript("`${name.toUpperCase()} in the browser`")]
                static string Where(string name) => name + " on the server";
                public static string Run() => Where("a" + 1);
            }
            """, CultureInfo.InvariantCulture));

        Assert.Equal(("Run", "a1 on the server", "A1 in the browser"), result);
    }

    [Theory]
    [InlineData("new System.Net.Http.HttpClient()", "'HttpClient' can't be used in the browser. Take it as a parameter instead: 'public static View Page(Model model, HttpClient http)'.")]
    [InlineData("new Func<System.Net.Http.HttpClient, Task>(async http => await http.GetStreamAsync(\"a\"))", "'HttpClient.GetStreamAsync' can't be used in the browser. Use a method that takes the address as a string: GetFromJsonAsync, GetStringAsync, GetAsync, PostAsJsonAsync, PutAsJsonAsync, PatchAsJsonAsync or DeleteAsync.")]
    [InlineData("new Action(() => { try { } catch (SystemException) { } })", "Catching SystemException isn't supported in the browser.")]
    [InlineData("DateTime.Now.Year", "'DateTime.Now' can't be used in the browser. The time is not the same on the server and in the browser. Send it in the view model.")]
    [InlineData("System.Text.RegularExpressions.Regex.IsMatch(\"a\", \"b\")", "'System.Text.RegularExpressions.Regex.IsMatch(string, string)' isn't available in the browser.")]
    [InlineData("Task.FromResult(1).Result", "'System.Threading.Tasks.Task<TResult>.Result' isn't available in the browser.")]
    [InlineData("new Func<IAsyncEnumerable<int>, Task>(async items => { await foreach (var item in items) { } })", "await foreach isn't supported in the browser.")]
    [InlineData("Environment.MachineName", "'System.Environment.MachineName' isn't available in the browser.")]
    [InlineData("Count++", "'Count' is shared by all visitors on the server. Use a signal, or make it readonly.")]
    [InlineData("1.5.ToString(\"E3\")", "The format \"E3\" isn't supported for 'double' in the browser.")]
    [InlineData("1.ToString(CultureInfo.GetCultureInfo(\"sv\"))", "The browser only has the current culture and CultureInfo.InvariantCulture.")]
    [InlineData("new Box { Size = 1 }.Grow()", "Changing the struct 'Box' isn't supported in the browser.")]
    [InlineData("new Func<int>(() => { var t = (1, 2); return t.Item1 = 3; })()", "Changing a tuple isn't supported in the browser.")]
    [InlineData("Helper()", "'System.IO.File.ReadAllText(string)' isn't available in the browser.")]
    [InlineData("(object)1", "The browser can't use a 'int' as an object. Make it a string first.")]
    public void What_the_browser_does_not_have_is_an_error(string expression, string message)
    {
        var errors = Translation.Errors($$"""
            public static class Test
            {
                struct Box { public int Size; public int Grow() => ++Size; }
                static int Count;
                static string Helper() => System.IO.File.ReadAllText("x");
                public static void Run() { var x = {{expression}}; }
            }
            """);

        Assert.Equal([message], errors);
    }

    [Theory]
    [InlineData("new Data(1)", "The server makes 'Data'. Take it as a parameter instead: 'public static View Page(Model model, Data name)'.")]
    [InlineData("new Func<Data, int>(data => data.Size)", "'Size' is only on the server. The browser can only call the methods in 'Data'.")]
    [InlineData("new Func<Data, int>(data => data.Total)", "'Total' is only on the server. The browser can only call the methods in 'Data'.")]
    [InlineData("new Func<Data, int>(data => data.Count())", "'Count' must return a Task, since the browser has to wait for the server.")]
    [InlineData("new Func<Data, int>(data => data.GetHashCode())", "'GetHashCode' isn't in a class marked [Server].")]
    [InlineData("new Func<Task>(() => Data.Clear())", "The browser can't call 'Clear'. It must be public, and not static, generic or with ref parameters.")]
    [InlineData("new Func<Data, Task>(data => data.Save(1))", "The browser can't call 'Save'. It must be public, and not static, generic or with ref parameters.")]
    [InlineData("new Func<Data, Task>(data => data.Hide())", "The browser can't call 'Hide'. It must be public, and not static, generic or with ref parameters.")]
    [InlineData("new Func<Data, Task>(data => data.Send(new Uri(\"/\")))", "'System.Uri' can't be made into JSON in the browser.")]
    [InlineData("new Func<Unmarked, Task>(data => data.Load())", "'Load' can't be called on 'Unmarked', since that isn't a class marked [Server].")]
    public void What_can_not_be_called_on_the_server_is_an_error(string expression, string message)
    {
        var errors = Translation.Errors($$"""
            [Pageside.Server]
            public class Data(int size)
            {
                public int Size = size;
                public int Total => Size;
                public int Count() => Size;
                public static Task Clear() => Task.CompletedTask;
                public Task Save<T>(T value) => Task.CompletedTask;
                internal Task Hide() => Task.CompletedTask;
                public Task Send(Uri address) => Task.CompletedTask;
                public Task Load() => Task.CompletedTask;
            }
            public class Unmarked() : Data(1);
            public static class Test
            {
                public static void Run() { var x = {{expression}}; }
            }
            """);

        Assert.Contains(message, errors);
    }

    [Fact]
    public void Numbers_are_written_the_same_as_in_DotNet()
    {
        var random = new Random(1);
        string[] formats = ["N2", "N0", "F0", "F1", "F3", "P1", "C2", "0.00", "#,##0.##", "0.###", "00.0"];
        foreach (var culture in new[] { "sv-SE", "en-US", "hi-IN", "de-CH" }.Select(CultureInfo.GetCultureInfo))
        {
            var engine = Translation.CreateEngine("""
                globalThis.write = (x, format, isDecimal) => {
                  const number = isDecimal ? net.decimal(x) : x
                  return format ? net.numberText(number, format) : isDecimal ? net.decimalText(number) : net.doubleText(number)
                }
                """, culture);
            for (var i = 0; i < 3000; i++)
            {
                var number = (random.NextDouble() - 0.5) * Math.Pow(10, random.Next(-6, 18));
                number = i % 3 == 0 ? Math.Round(number, 3) : i % 7 == 0 ? Math.Round(number * 8) / 8 : number;
                Assert.Equal(number.ToString(culture), (string?)engine.Invoke("write", number, null, false));
                var format = formats[i % formats.Length];
                Assert.Equal((format, number, number.ToString(format, culture)), (format, number, (string?)engine.Invoke("write", number, format, false)));
                if (Math.Abs(number) is < 1e15 and > 1e-9)
                {
                    var exact = Math.Round((decimal)number, random.Next(0, 6));
                    Assert.Equal((format, exact, exact.ToString(format, culture)), (format, exact, (string?)engine.Invoke("write", exact.ToString(CultureInfo.InvariantCulture), format, true)));
                    Assert.Equal(exact.ToString(culture), (string?)engine.Invoke("write", exact.ToString(CultureInfo.InvariantCulture), null, true));
                }
            }
        }
    }

    [Fact]
    public void Decimals_are_calculated_the_same_as_in_DotNet()
    {
        var random = new Random(2);
        var engine = Translation.CreateEngine("""
            const functions = {
              Add: net.decimalAdd, Subtract: net.decimalSubtract, Multiply: net.decimalMultiply, Divide: net.decimalDivide, Remainder: net.decimalRemainder,
            }
            globalThis.calculate = (name, a, b) => net.decimalText(functions[name](net.decimal(a), net.decimal(b)))
            """, CultureInfo.InvariantCulture);
        for (var i = 0; i < 5000; i++)
        {
            var (a, b) = (Next(), Next());
            foreach (var (name, result) in new (string, Func<decimal>)[]
                { ("Add", () => a + b), ("Subtract", () => a - b), ("Multiply", () => a * b), ("Divide", () => a / b), ("Remainder", () => a % b) })
            {
                string expected;
                try
                {
                    expected = result().ToString(CultureInfo.InvariantCulture);
                }
                catch (Exception e) when (e is OverflowException or DivideByZeroException)
                {
                    continue;
                }

                var actual = engine.Invoke("calculate", name, a.ToString(CultureInfo.InvariantCulture), b.ToString(CultureInfo.InvariantCulture));
                Assert.Equal($"{a} {name} {b} = {expected}", $"{a} {name} {b} = {actual}");
            }
        }

        decimal Next() => new(random.Next(), i32(3), i32(9), random.Next(2) == 0, (byte)random.Next(0, 29));
        int i32(int often) => random.Next(often) == 0 ? random.Next() : 0;
    }

    private static void Same(List<(string Method, string DotNet, string JavaScript)> results, Func<string, string> name)
    {
        var wrong = results.Where(r => r.DotNet != r.JavaScript).Select(r => $"{name(r.Method)}\n  .NET:    {r.DotNet}\n  browser: {r.JavaScript}");
        Assert.True(results.TrueForAll(r => r.DotNet == r.JavaScript), string.Join("\n", wrong));
    }

    [Theory]
    [InlineData("x => x", null)]
    [InlineData("x => x.Name.Length", null)]
    [InlineData("x => x.Size + 1", null)]
    [InlineData("x => x.Double", null)]
    [InlineData("x => x.Numbers", "int[]")]
    [InlineData("x => x.At", "System.DateTimeOffset")]
    public void What_can_not_be_a_field_is_an_error(string property, string? type)
    {
        var errors = Translation.Errors($$"""
            public record Data(string Name, int Size, int[] Numbers, DateTimeOffset At) { public int Double => Size * 2; }
            public static class Test
            {
                public static void Run(Data data) { var x = Form(data, "").Field({{property}}); }
            }
            """);

        Assert.Equal([type is null
            ? "A field must be for a property that has a value, as in form.Field(order => order.Customer)."
            : $"A field can't have the type '{type}'."], errors);
    }

    [Fact]
    public void A_file_can_not_be_sent_as_JSON()
    {
        var errors = Translation.Errors("""
            public record Inner(List<Microsoft.AspNetCore.Http.IFormFile> Files, Inner? Other);
            public record Data(string Name, Inner Inner);
            public static class Test
            {
                public static Task Run(HttpClient http, Data data) => http.PostAsJsonAsync("/", data);
            }
            """);

        Assert.Equal(["There can be a file in 'Data', and that can't be sent as JSON. Send it to a method in a class marked [Server]."], errors);
    }

    [Theory]
    [InlineData("Field(x => x.Inner!.Name)", "The form can't fill in something in 'Inner', since that can be null.")]
    [InlineData("List(x => x.Inner!.Names)", "The form can't fill in something in 'Inner', since that can be null.")]
    [InlineData("Field(x => x.Point!.Value.X)", "The form can't fill in something in 'Point', since that can be null.")]
    [InlineData("List(x => x.Name)", "The rows of a form can't be in the type 'string'.")]
    [InlineData("List(x => x.Sizes)", "The rows of a form can't be in the type 'System.Collections.Generic.Dictionary<string, int>'.")]
    [InlineData("List(x => x.Names.Take(2))", "The rows must be for a property that is a list, as in form.List(order => order.Lines).")]
    [InlineData("List(x => x.Names).Rows[0].Field(n => n.Length)", "A field must be for a property that has a value, as in form.Field(order => order.Customer).")]
    [InlineData("Field(x => data.Name)", "A field must be for a property that has a value, as in form.Field(order => order.Customer).")]
    public void What_a_form_can_not_reach_is_an_error(string part, string error)
    {
        var errors = Translation.Errors($$"""
            public record struct Point(int X);
            public record Data(string Name, string[] Names, Dictionary<string, int> Sizes, Data? Inner, Point? Point);
            public static class Test
            {
                public static void Run(Data data) { var x = Form(data, "").{{part}}; }
            }
            """);

        Assert.Equal([error], errors);
    }
}
