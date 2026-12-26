using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Norrsken.Tests;

public sealed class TypeScriptTests
{
    private static readonly JsonSerializerOptions s_web = new(JsonSerializerDefaults.Web) { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    private enum Size { Small, ExtraLarge }

    [Flags]
    private enum Days { Monday = 1, Friday = 16 }

    private sealed record Values(
        string Text, char Letter, Guid Id, DateOnly Day, DateTimeOffset? Time, byte[] Data, int Count, decimal Price, double? Weight, bool Yes,
        Size Size, Size? MaybeSize, Days Days, object Any, Uri? Link);

    [Fact]
    public void Values_have_the_type_that_they_have_in_the_JSON() =>
        AssertTypes<Values>(s_web, """
            export type Values = {
              text: string
              letter: string
              id: string
              day: string
              time: string | null
              data: string
              count: number
              price: number
              weight: number | null
              yes: boolean
              size: Size
              maybeSize: Size | null
              days: Days
              any: unknown
              link: string | null
            }

            export type Size = 0 | 1

            export type Days = number
            """);

    private sealed record Collections(
        List<string> Texts, string?[] MaybeTexts, IReadOnlyList<int?>? Numbers, Dictionary<string, Size> Sizes,
        IReadOnlyDictionary<int, List<string>?> Lists, Node Node, PageOf<Node> Page);

    private sealed record Node(IEnumerable<Node> Children, Node? Parent);

    private sealed record PageOf<T>(T[] Items, T First, T? Last, IReadOnlyList<T?> Some, int Total);

    [Fact]
    public void Collections_know_if_they_can_have_null_in_them() =>
        AssertTypes<Collections>(s_web, """
            export type Collections = {
              texts: string[]
              maybeTexts: (string | null)[]
              numbers: (number | null)[] | null
              sizes: Record<string, Size>
              lists: Record<string, string[] | null>
              node: Node
              page: PageOfOfNode
            }

            export type Size = 0 | 1

            export type Node = {
              children: Node[]
              parent: Node | null
            }

            export type PageOfOfNode = {
              items: Node[]
              first: Node
              last: Node | null
              some: (Node | null)[]
              total: number
            }
            """);

    private sealed class Settings
    {
        [JsonPropertyName("first-name")]
        public string Name { get; set; } = "";

        [JsonIgnore]
        public string Secret { get; set; } = "";

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Note { get; set; }

        [JsonConverter(typeof(JsonStringEnumConverter<Size>))]
        public Size Size { get; set; }

        [JsonNumberHandling(JsonNumberHandling.WriteAsString)]
        public long Number { get; set; }

        [JsonConverter(typeof(YesOrNo))]
        public bool Own { get; set; }

        public int SetOnly { set { } }

        [JsonExtensionData]
        public Dictionary<string, object>? More { get; set; }
    }

    private sealed class YesOrNo : JsonConverter<bool>
    {
        public override bool Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => reader.GetString() == "yes";

        public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options) => writer.WriteStringValue(value ? "yes" : "no");
    }

    [Fact]
    public void Attributes_for_JSON_count() =>
        AssertTypes<Settings>(s_web, """
            export type Settings = {
              'first-name': string
              note?: string
              size: 'Small' | 'ExtraLarge'
              number: string
              own: unknown
              [name: string]: unknown
            }
            """);

    private sealed record Few(string? Name, Size Size, int Count);

    [Fact]
    public void The_apps_settings_for_JSON_count()
    {
        var options = new JsonSerializerOptions(s_web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseUpper,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower) },
        };

        AssertTypes<Few>(options, """
            export type Few = {
              NAME?: string
              SIZE: Size
              COUNT: number
            }

            export type Size = 'small' | 'extra-large'
            """);
    }

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
    [JsonDerivedType(typeof(Card), "card")]
    [JsonDerivedType(typeof(Invoice), "invoice")]
    private abstract record Payment;

    private sealed record Card(string Number) : Payment;

    private sealed record Invoice(string Address) : Payment;

    private sealed record Checkout(Payment Payment);

    [Fact]
    public void A_base_type_is_one_of_its_derived_types() =>
        AssertTypes<Checkout>(s_web, """
            export type Checkout = {
              payment: Payment
            }

            export type Payment =
              | { kind: 'card' } & Card
              | { kind: 'invoice' } & Invoice

            export type Card = {
              number: string
            }

            export type Invoice = {
              address: string
            }
            """);

    private sealed class First
    {
        public sealed record Row(int A);
    }

    private sealed class Second
    {
        public sealed record Row(int B);
    }

    [Fact]
    public void Types_with_the_same_name_are_told_apart()
    {
        var module = TypeScript.Module([typeof(First.Row), typeof(Second.Row)], s_web);

        Assert.Contains("export type Row = {\n  a: number\n}", module);
        Assert.Contains("export type SecondRow = {\n  b: number\n}", module);
    }

    private static void AssertTypes<T>(JsonSerializerOptions options, string expected)
    {
        var module = TypeScript.Module([typeof(T)], options);

        Assert.Equal(expected.ReplaceLineEndings("\n"), module[(module.IndexOf("\n\n") + 2)..].TrimEnd('\n'));
    }
}
