namespace Norrsken.Glimt;

/// <summary>Something that can be open or closed.</summary>
public abstract class Openable
{
    private readonly Signal<bool> _isOpen;

    internal Openable(string id, Signal<bool> isOpen) => (Id, _isOpen) = (id, isOpen);

    /// <summary>Whether it is open.</summary>
    [JavaScript("self.isOpen")]
    public bool IsOpen => _isOpen.Value;

    internal string Id { get; }

    internal string Expanded => Text(IsOpen);

    /// <summary>Opens it.</summary>
    [JavaScript("self.open()")]
    public void Open() => _isOpen.Value = true;

    /// <summary>Closes it.</summary>
    [JavaScript("self.close()")]
    public void Close() => _isOpen.Value = false;

    internal static string Text(bool value) => value ? "true" : "false";

    internal static string? Disabled(bool isDisabled) => isDisabled ? "true" : null;
}

/// <summary>A button that shows and hides what comes after it.</summary>
public sealed class Disclosure : Openable
{
    internal Disclosure(string id, Signal<bool> isOpen) : base(id, isOpen)
    {
    }

    /// <summary>For the button.</summary>
    [JavaScript("self.button")]
    public Attributes Button => new()
    {
        ["id"] = $"{Id}-button",
        ["type"] = "button",
        ["aria-expanded"] = Expanded,
        ["aria-controls"] = Id,
    };

    /// <summary>For what is shown and hidden.</summary>
    [JavaScript("self.panel")]
    public Attributes Panel => new() { ["id"] = Id, ["hidden"] = !IsOpen };
}

/// <summary>Something that opens beside a button.</summary>
public sealed class Popover : Openable
{
    internal Popover(string id, Signal<bool> isOpen) : base(id, isOpen)
    {
    }

    /// <summary>For the button.</summary>
    [JavaScript("self.button")]
    public Attributes Button => ButtonFor(this);

    /// <summary>For what opens.</summary>
    [JavaScript("self.panel")]
    public Attributes Panel => PanelFor(this);

    internal static Attributes ButtonFor(Openable popover) => new()
    {
        ["id"] = $"{popover.Id}-button",
        ["type"] = "button",
        ["popovertarget"] = popover.Id,
        ["aria-expanded"] = popover.Expanded,
        ["aria-controls"] = popover.Id,
    };

    internal static Attributes PanelFor(Openable popover) => new() { ["id"] = popover.Id, ["popover"] = "auto" };
}

/// <summary>A button with a list of things to do.</summary>
public sealed class Menu : Openable
{
    internal Menu(string id, Signal<bool> isOpen) : base(id, isOpen)
    {
    }

    /// <summary>For the button.</summary>
    [JavaScript("self.button")]
    public Attributes Button => new(Popover.ButtonFor(this)) { ["aria-haspopup"] = "menu" };

    /// <summary>For the element around the items.</summary>
    [JavaScript("self.list")]
    public Attributes List => new(Popover.PanelFor(this))
    {
        ["tabindex"] = "-1",
        ["role"] = "menu",
        ["aria-labelledby"] = $"{Id}-button",
    };

    /// <summary>For an item. Use a button with <c>onclick</c>, or a link.</summary>
    [JavaScript("self.item(isDisabled)")]
    public Attributes Item(bool isDisabled = false) => new()
    {
        ["role"] = "menuitem",
        ["tabindex"] = "-1",
        ["disabled"] = isDisabled,
        ["aria-disabled"] = Disabled(isDisabled),
    };
}

/// <summary>A button that shows the chosen value and opens a list of others.</summary>
public sealed class Listbox : Openable
{
    private readonly Signal<string?> _value;

    internal Listbox(string id, Signal<string?> value, Signal<bool> isOpen) : base(id, isOpen) => _value = value;

    /// <summary>For the label. It is needed, since it names both the button and the list.</summary>
    [JavaScript("self.label")]
    public Attributes Label => new() { ["id"] = $"{Id}-label", ["for"] = $"{Id}-button" };

    /// <summary>For the button. What is in it should tell what is chosen.</summary>
    [JavaScript("self.button")]
    public Attributes Button => new(Popover.ButtonFor(this))
    {
        ["aria-haspopup"] = "listbox",
        ["aria-labelledby"] = $"{Id}-label {Id}-button",
    };

    /// <summary>For the element around the options.</summary>
    [JavaScript("self.list")]
    public Attributes List => new(Popover.PanelFor(this))
    {
        ["tabindex"] = "-1",
        ["role"] = "listbox",
        ["aria-labelledby"] = $"{Id}-label",
    };

    /// <summary>For an option.</summary>
    [JavaScript("self.option(value, isDisabled)")]
    public Attributes Option(string value, bool isDisabled = false) => new()
    {
        ["role"] = "option",
        ["tabindex"] = "-1",
        ["aria-selected"] = Text(_value.Value == value),
        ["data-value"] = value,
        ["disabled"] = isDisabled,
        ["aria-disabled"] = Disabled(isDisabled),
    };
}

/// <summary>A field that searches among the values to choose from.</summary>
public sealed class Combobox : Openable
{
    private readonly Signal<string?> _value;
    private readonly Func<string, string>? _text;

    internal Combobox(string id, Signal<string?> value, Func<string, string>? text, Signal<bool> isOpen) : base(id, isOpen) =>
        (_value, _text) = (value, text);

    /// <summary>What the user is searching for. Empty when the field shows the chosen value. Show the options that fit.</summary>
    [JavaScript("self.query")]
    public string Query => "";

    /// <summary>For the label. It is needed, since it names both the field and the list.</summary>
    [JavaScript("self.label")]
    public Attributes Label => new() { ["id"] = $"{Id}-label", ["for"] = $"{Id}-input" };

    /// <summary>For the field.</summary>
    [JavaScript("self.input")]
    public Attributes Input => new()
    {
        ["id"] = $"{Id}-input",
        ["role"] = "combobox",
        ["autocomplete"] = "off",
        ["value"] = _value.Value is { } value ? _text?.Invoke(value) ?? value : "",
        ["aria-autocomplete"] = "list",
        ["aria-expanded"] = Expanded,
        ["aria-controls"] = Id,
    };

    /// <summary>For a button that shows all options. It isn't needed, and has to have a name for screen readers.</summary>
    [JavaScript("self.button")]
    public Attributes Button => new()
    {
        ["type"] = "button",
        ["tabindex"] = "-1",
        ["aria-expanded"] = Expanded,
        ["aria-controls"] = Id,
    };

    /// <summary>For the element around the options.</summary>
    [JavaScript("self.list")]
    public Attributes List => new()
    {
        ["id"] = Id,
        ["role"] = "listbox",
        ["popover"] = "manual",
        ["aria-labelledby"] = $"{Id}-label",
    };

    /// <summary>For an option. The one that Enter chooses has the attribute <c>data-active</c>.</summary>
    [JavaScript("self.option(value, isDisabled)")]
    public Attributes Option(string value, bool isDisabled = false) => new()
    {
        ["id"] = $"{Id}-option-{Uri.EscapeDataString(value)}",
        ["role"] = "option",
        ["aria-selected"] = Text(_value.Value == value),
        ["data-value"] = value,
        ["disabled"] = isDisabled,
        ["aria-disabled"] = Disabled(isDisabled),
    };
}

/// <summary>A short text about something, such as a button with only an icon.</summary>
public sealed class Tooltip
{
    private readonly string _id;
    private readonly Signal<bool> _isOpen;

    internal Tooltip(string id, Signal<bool> isOpen) => (_id, _isOpen) = (id, isOpen);

    /// <summary>Whether it is shown.</summary>
    [JavaScript("self.isOpen")]
    public bool IsOpen => _isOpen.Value;

    /// <summary>For what the text is about. It must be possible to give it focus.</summary>
    [JavaScript("self.trigger")]
    public Attributes Trigger => new() { ["id"] = $"{_id}-trigger", ["aria-describedby"] = _id };

    /// <summary>For the text.</summary>
    [JavaScript("self.tip")]
    public Attributes Tip => new() { ["id"] = _id, ["role"] = "tooltip", ["popover"] = "hint" };
}

/// <summary>Something that the user must finish or close before going on.</summary>
public sealed class Dialog : Openable
{
    private readonly bool _isAlert;

    internal Dialog(string id, Signal<bool> isOpen, bool isAlert) : base(id, isOpen) => _isAlert = isAlert;

    /// <summary>For a button that opens it. It can be opened with <see cref="Openable.Open"/> as well.</summary>
    [JavaScript("self.openButton")]
    public Attributes OpenButton => new() { ["type"] = "button", ["aria-haspopup"] = "dialog" };

    /// <summary>For the <c>dialog</c> element.</summary>
    [JavaScript("self.element")]
    public Attributes Element => new()
    {
        ["id"] = Id,
        ["role"] = _isAlert ? "alertdialog" : null,
        ["closedby"] = _isAlert ? "closerequest" : "any",
        ["aria-labelledby"] = $"{Id}-title",
        ["aria-describedby"] = _isAlert ? $"{Id}-description" : null,
    };

    /// <summary>For the heading. It is needed, since it names the dialog.</summary>
    [JavaScript("self.title")]
    public Attributes Title => new() { ["id"] = $"{Id}-title" };

    /// <summary>For the text that tells what an alert is about.</summary>
    [JavaScript("self.description")]
    public Attributes Description => new() { ["id"] = $"{Id}-description" };

    /// <summary>For a button that closes it.</summary>
    [JavaScript("self.closeButton")]
    public Attributes CloseButton => new() { ["type"] = "button" };
}

/// <summary>Tabs, where one panel is shown at a time.</summary>
public sealed class Tabs
{
    private readonly string _id;
    private readonly Signal<string> _value;
    private readonly bool _isVertical;

    internal Tabs(string id, Signal<string> value, bool isVertical) => (_id, _value, _isVertical) = (id, value, isVertical);

    /// <summary>For the element around the tabs.</summary>
    [JavaScript("self.list")]
    public Attributes List => new() { ["role"] = "tablist", ["aria-orientation"] = _isVertical ? "vertical" : null };

    /// <summary>For the button of a tab.</summary>
    [JavaScript("self.tab(value, isDisabled)")]
    public Attributes Tab(string value, bool isDisabled = false) => new()
    {
        ["id"] = TabId(value),
        ["type"] = "button",
        ["role"] = "tab",
        ["tabindex"] = _value.Value == value ? "0" : "-1",
        ["aria-selected"] = Openable.Text(_value.Value == value),
        ["aria-controls"] = PanelId(value),
        ["data-value"] = value,
        ["disabled"] = isDisabled,
        ["aria-disabled"] = Openable.Disabled(isDisabled),
    };

    /// <summary>For what the tab shows.</summary>
    [JavaScript("self.panel(value)")]
    public Attributes Panel(string value) => new()
    {
        ["id"] = PanelId(value),
        ["role"] = "tabpanel",
        ["tabindex"] = "0",
        ["aria-labelledby"] = TabId(value),
        ["hidden"] = _value.Value != value,
    };

    private string TabId(string value) => $"{_id}-tab-{Uri.EscapeDataString(value)}";

    private string PanelId(string value) => $"{_id}-panel-{Uri.EscapeDataString(value)}";
}

/// <summary>The columns that a table can be sorted by.</summary>
public sealed class Sorting
{
    internal Sorting(string? column, bool isDescending) => (Column, IsDescending) = (column, isDescending);

    /// <summary>The column that it is sorted by, or null.</summary>
    [JavaScript("self.column")]
    public string? Column { get; }

    /// <summary>Whether it begins with the largest.</summary>
    [JavaScript("self.isDescending")]
    public bool IsDescending { get; }

    /// <summary>For the <c>th</c> of a column.</summary>
    [JavaScript("self.header(column)")]
    public Attributes Header(string column) => new()
    {
        ["scope"] = "col",
        ["aria-sort"] = Column != column ? null : IsDescending ? "descending" : "ascending",
    };

    /// <summary>For the button in the <c>th</c>.</summary>
    [JavaScript("self.button(column)")]
    public Attributes Button(string column) => new() { ["type"] = "button" };
}

/// <summary>A text that turns into a field when the user wants to change it.</summary>
public sealed class Editable
{
    private readonly string _id;

    internal Editable(string id) => _id = id;

    /// <summary>Whether to show the field instead of the button.</summary>
    [JavaScript("self.isEditing")]
    public bool IsEditing => false;

    /// <summary>For the button with the text.</summary>
    [JavaScript("self.button")]
    public Attributes Button => new() { ["id"] = $"{_id}-button", ["type"] = "button" };

    /// <summary>For the field. It has to have a name for screen readers, such as with <c>aria-label</c>.</summary>
    [JavaScript("self.input")]
    public Attributes Input => new() { ["id"] = _id, ["autocomplete"] = "off", ["enterkeyhint"] = "done" };

    /// <summary>Shows the field, as when the user clicks on the button.</summary>
    [JavaScript("self.edit()")]
    public void Edit()
    {
    }
}
