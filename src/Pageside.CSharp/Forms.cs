using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.AspNetCore.Http;

namespace Pageside.CSharp;

/// <summary>What has fields: a <see cref="Form{T}"/>, or a <see cref="FormRow{T}"/> in it.</summary>
/// <typeparam name="T">What the fields fill in.</typeparam>
public abstract class FormPart<T>
{
    private readonly string _prefix;

    /// <param name="id">The id of the form.</param>
    /// <param name="prefix">What the names of the fields begin with.</param>
    private protected FormPart(string id, string prefix) => (Id, _prefix) = (id, prefix);

    private protected string Id { get; }

    private protected abstract T Now { get; }

    /// <summary>
    /// A field for a property, as in <c>form.Field(order => order.Customer)</c>. It can be in an object in another, as in
    /// <c>form.Field(order => order.Address.City)</c>. When a row in a list is only a text or such, <c>row.Field(tag => tag)</c> is the
    /// field for it.
    /// </summary>
    public Field<TField> Field<TField>(Expression<Func<T, TField>> property)
    {
        var (name, value, last) = Find(property.Body);
        return new(Id, name, last, (TField)value!);
    }

    /// <summary>The rows in a list, as in <c>form.List(order => order.Lines)</c>, when the user fills in fields for each of them.</summary>
    public FormList<TItem> List<TItem>(Expression<Func<T, IEnumerable<TItem>>> property)
    {
        var (name, value, _) = Find(property.Body is UnaryExpression { NodeType: ExpressionType.Convert } list ? list.Operand : property.Body);
        return new(Id, name, (IEnumerable<TItem>?)value ?? []);
    }

    /// <summary>The name and the value of what an expression leads to, and the last property on the way.</summary>
    private (string Name, object? Value, PropertyInfo? Property) Find(Expression path)
    {
        var properties = new Stack<PropertyInfo>();
        while (path is MemberExpression { Member: PropertyInfo property, Expression: { } inner })
        {
            properties.Push(property);
            path = inner;
        }

        if (path is not ParameterExpression || (properties.Count == 0 && this is not FormRow<T>))
        {
            throw new ArgumentException("It must be a property, as in form.Field(order => order.Customer).", nameof(path));
        }

        var value = properties.Aggregate((object?)Now, (owner, property) =>
            property.GetValue(owner ?? throw new ArgumentException($"What '{property.Name}' is in can't be null when the form begins.")));
        return (_prefix + string.Join('.', properties.Select(p => p.Name)), value, properties.LastOrDefault());
    }
}

/// <summary>
/// A form that the page sends to the server, with errors at the fields that they are about. Create one with
/// <see cref="Reactive.Form"/>, and spread what it has on your own elements.
/// </summary>
/// <remarks>The rest of it is in client/form.js, so the two must be changed together.</remarks>
/// <typeparam name="T">What the fields fill in, such as a record that a method on the server takes.</typeparam>
public sealed class Form<T> : FormPart<T> where T : notnull
{
    internal Form(string id, T value) : base(id, "") => Value = value;

    /// <summary>
    /// What is in the fields now, and what the form began with in the rest. Give it another value to fill in the fields again.
    /// </summary>
    public T Value { get; set; }

    /// <summary>Whether it is on its way to the server. It can't be sent again until there is an answer.</summary>
    public bool IsSending => false;

    /// <summary>What went wrong, when it isn't about a field on the page. Otherwise it is empty.</summary>
    public string Message => "";

    /// <summary>For the element that shows <see cref="Message"/>. It is hidden when there is nothing to show.</summary>
    public Attributes Error => new() { ["role"] = "alert", ["hidden"] = true };

    /// <summary>For the <c>form</c> element.</summary>
    /// <param name="send">
    /// Runs with what is in the fields when the user sends the form. What the server says is wrong is shown at the fields, and
    /// other exceptions as <see cref="Message"/>.
    /// </param>
    // Without JavaScript nothing answers. Then post at least keeps what was written out of the address.
    public Attributes Element(Func<T, Task> send) => new() { ["id"] = Id, ["method"] = "post" };

    /// <summary>Fills in the fields with what the form began with, or was last given, and forgets the errors.</summary>
    public void Reset()
    {
    }

    private protected override T Now => Value;
}

/// <summary>A list in a form, with fields for each row.</summary>
/// <typeparam name="T">What a row fills in.</typeparam>
public sealed class FormList<T>
{
    private readonly string _id;

    internal FormList(string form, string name, IEnumerable<T> items)
    {
        _id = $"{form}-{name}";
        Rows = [.. items.Select((item, i) => new FormRow<T>(form, $"{name}.{i}", i, item))];
    }

    /// <summary>The rows now. Show them with <c>For</c>.</summary>
    public IReadOnlyList<FormRow<T>> Rows { get; }

    /// <summary>What is wrong with the list itself, such as that it is empty. Otherwise it is an empty string.</summary>
    public string Message => "";

    /// <summary>For the element that shows <see cref="Message"/>. It is hidden when there is nothing to show.</summary>
    public Attributes Error => new() { ["role"] = "alert", ["id"] = $"{_id}-error", ["hidden"] = true };

    /// <summary>For a button that adds a row at the end. The first field in the row gets the focus.</summary>
    /// <param name="value">Gives what the fields in the new row begin with.</param>
    public Attributes AddButton(Func<T> value) => new() { ["type"] = "button", ["id"] = $"{_id}-add" };

    /// <summary>Adds a row at the end, and leaves the focus where it is.</summary>
    /// <param name="value">What its fields begin with.</param>
    public void Add(T value)
    {
    }
}

/// <summary>A row in a <see cref="FormList{T}"/>.</summary>
/// <typeparam name="T">What it fills in.</typeparam>
public sealed class FormRow<T> : FormPart<T>
{
    private readonly string _id;

    internal FormRow(string form, string name, int index, T value) : base(form, $"{name}.") =>
        (_id, Index, Value) = ($"{form}-{name}", index, value);

    /// <summary>Where in the list it is now, from 0.</summary>
    public int Index { get; }

    /// <summary>What is in its fields now, and what it began with in the rest.</summary>
    public T Value { get; }

    /// <summary>
    /// For a button that removes the row. The button in the next row then gets the focus, or else the one in the row before, or the one
    /// that adds a row.
    /// </summary>
    public Attributes RemoveButton => new() { ["type"] = "button", ["id"] = $"{_id}-remove" };

    /// <summary>Removes the row.</summary>
    public void Remove()
    {
    }

    private protected override T Now => Value;
}

/// <summary>A field in a form, whatever is in it.</summary>
public abstract class Field
{
    private readonly PropertyInfo? _property;

    private protected Field(string form, string name, PropertyInfo? property) => (Id, Name, _property) = ($"{form}-{name}", name, property);

    private protected string Id { get; }

    private protected string Name { get; }

    /// <summary>Whether something must be filled in, since there is no value for an empty field.</summary>
    private protected bool IsRequired => Type.IsValueType && Nullable.GetUnderlyingType(Type) is null && Type != typeof(bool);

    /// <summary>What is wrong with it, or an empty string.</summary>
    public string Message => "";

    /// <summary>For the label.</summary>
    public Attributes Label => new() { ["for"] = Id };

    /// <summary>For the element that shows <see cref="Message"/>. It is hidden when there is nothing to show.</summary>
    public Attributes Error => new() { ["id"] = $"{Id}-error", ["hidden"] = true };

    /// <summary>
    /// For the <c>fieldset</c> around the radio buttons that <see cref="Field{T}.Radio"/> gives. Its <c>legend</c> is what the buttons
    /// have in common.
    /// </summary>
    public Attributes Group => new() { ["role"] = "radiogroup" };

    /// <summary>
    /// For the <c>input</c>, <c>select</c> or <c>textarea</c>. An input gets the type that fits, such as a date. Attributes that
    /// you write yourself on the element count before these.
    /// </summary>
    public Attributes Input
    {
        get
        {
            var hasSeveral = typeof(IEnumerable<IFormFile>).IsAssignableFrom(Type);
            if (hasSeveral || Type == typeof(IFormFile))
            {
                return new()
                {
                    ["type"] = "file",
                    ["multiple"] = hasSeveral,
                    ["accept"] = Rule<FileTypesAttribute>() is { } rule ? string.Join(',', rule.Types) : null,
                    ["required"] = !hasSeveral && _property is not null && new NullabilityInfoContext().Create(_property).ReadState == NullabilityState.NotNull,
                    ["id"] = Id,
                    ["name"] = Name,
                };
            }

            var type = Nullable.GetUnderlyingType(Type) ?? Type;
            var isFlag = Type == typeof(bool);
            var isNumber = !type.IsEnum && System.Type.GetTypeCode(type) is >= TypeCode.SByte and <= TypeCode.Decimal;
            return new()
            {
                ["type"] = isFlag ? "checkbox"
                    : isNumber ? "number"
                    : type == typeof(DateOnly) ? "date"
                    : type == typeof(TimeOnly) ? "time"
                    : type == typeof(DateTime) ? "datetime-local"
                    : null,
                // Otherwise the browser only takes whole numbers, and whole minutes from the time that is there.
                ["step"] = type == typeof(decimal) || type == typeof(double) || type == typeof(float)
                    || type == typeof(TimeOnly) || type == typeof(DateTime) ? "any" : null,
                ["required"] = IsRequired,
                ["id"] = Id,
                ["name"] = Name,
                [isFlag ? "checked" : "value"] = isFlag ? Content : Text(Content),
            };
        }
    }

    private protected abstract Type Type { get; }

    private protected abstract object? Content { get; }

    /// <summary>An attribute on the property. A record has it on the parameter of the constructor.</summary>
    private TRule? Rule<TRule>() where TRule : Attribute => _property?.GetCustomAttribute<TRule>()
        ?? _property?.DeclaringType!.GetConstructors().SelectMany(c => c.GetParameters())
            .FirstOrDefault(p => p.Name == _property.Name && p.ParameterType == _property.PropertyType)?.GetCustomAttribute<TRule>();

    /// <summary>A value as fields have it, which is the same in all languages.</summary>
    private protected static string Text(object? value) => value switch
    {
        bool isTrue => isTrue ? "true" : "false",
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        TimeOnly time => WithoutSeconds(time.ToString("HH:mm:ss", CultureInfo.InvariantCulture)),
        DateTime time => WithoutSeconds(time.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)),
        IFormattable other => other.ToString(null, CultureInfo.InvariantCulture),
        _ => value?.ToString() ?? "",
    };

    private static string WithoutSeconds(string time) => time.EndsWith(":00") ? time[..^3] : time;
}

/// <summary>A field in a form.</summary>
/// <typeparam name="T">What is in it. Use one that can be null, such as <c>decimal?</c>, for a field that begins empty.</typeparam>
public sealed class Field<T> : Field
{
    internal Field(string form, string name, PropertyInfo? property, T value) : base(form, name, property) => Value = value;

    /// <summary>What is in it now. While it can't be read, such as an empty field for a number, it is the default value.</summary>
    public T Value { get; set; }

    /// <summary>
    /// A radio button that gives the field a value, for a field that is a few of them instead of one <c>input</c>. Put
    /// <see cref="Field.Group"/> on the element around them.
    /// </summary>
    /// <param name="value">What is in the field when this one is chosen.</param>
    public RadioButton Radio(T value) => new(Id, Name, Text(value), EqualityComparer<T>.Default.Equals(value, Value), IsRequired);

    private protected override Type Type => typeof(T);

    private protected override object? Content => Value;
}

/// <summary>One of the radio buttons for a field.</summary>
public sealed class RadioButton
{
    private readonly string _id;

    internal RadioButton(string field, string name, string value, bool isChosen, bool isRequired)
    {
        // An id can't have a space in it.
        _id = $"{field}-{value.Replace("%", "%25").Replace(" ", "%20")}";
        Input = new()
        {
            ["type"] = "radio", ["required"] = isRequired, ["id"] = _id, ["name"] = name, ["value"] = value, ["checked"] = isChosen,
        };
    }

    /// <summary>For the <c>input</c>.</summary>
    public Attributes Input { get; }

    /// <summary>For the label.</summary>
    public Attributes Label => new() { ["for"] = _id };
}
