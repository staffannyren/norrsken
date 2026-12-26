using static Norrsken.Glimt.Markup;
using static Norrsken.Glimt.Reactive;

[assembly: Norrsken.Glimt.JavaScriptModule("headless", IsCompact = true)]

namespace Norrsken.Glimt;

/// <summary>
/// Components without looks. They know about the keyboard, the focus and screen readers, and you write the markup and the
/// CSS. Spread what they have on your own elements, as in <c>&lt;button {...menu.Button}&gt;</c>.
/// </summary>
/// <remarks>
/// The server only writes the attributes that a component has from the start. The rest is in headless.js, which React and
/// SolidJS use too, so the two must be changed together.
/// </remarks>
public static class Headless
{
    /// <summary>A button that shows and hides what comes after it.</summary>
    /// <param name="isOpen">Whether it is open. Leave it out to let the component keep track itself.</param>
    [JavaScript("headless.disclosure($.uniqueId(), isOpen ?? $.signal(false))")]
    public static Disclosure Disclosure(Signal<bool>? isOpen = null) => new(UniqueId(), isOpen ?? Signal(false));

    /// <summary>Tabs, where one panel is shown at a time.</summary>
    /// <param name="value">The value of the tab that is shown.</param>
    /// <param name="isVertical">Whether the tabs are above each other.</param>
    [JavaScript("headless.tabs($.uniqueId(), value, { isVertical })")]
    public static Tabs Tabs(Signal<string> value, bool isVertical = false) => new(UniqueId(), value, isVertical);

    /// <summary>Something that opens beside a button.</summary>
    /// <param name="isOpen">Whether it is open. Leave it out to let the component keep track itself.</param>
    [JavaScript("headless.mount(headless.popover($.uniqueId(), isOpen ?? $.signal(false)), $.effect, $.onCleanup)")]
    public static Popover Popover(Signal<bool>? isOpen = null) => new(UniqueId(), isOpen ?? Signal(false));

    /// <summary>A button with a list of things to do.</summary>
    /// <param name="isOpen">Whether it is open. Leave it out to let the component keep track itself.</param>
    [JavaScript("headless.mount(headless.menu($.uniqueId(), isOpen ?? $.signal(false)), $.effect, $.onCleanup)")]
    public static Menu Menu(Signal<bool>? isOpen = null) => new(UniqueId(), isOpen ?? Signal(false));

    /// <summary>A button that shows the chosen value and opens a list of others.</summary>
    /// <param name="value">What is chosen, or null.</param>
    /// <param name="isOpen">Whether it is open. Leave it out to let the component keep track itself.</param>
    [JavaScript("headless.mount(headless.listbox($.uniqueId(), value, isOpen ?? $.signal(false)), $.effect, $.onCleanup)")]
    public static Listbox Listbox(Signal<string?> value, Signal<bool>? isOpen = null) =>
        new(UniqueId(), value, isOpen ?? Signal(false));

    /// <summary>A field that searches among the values to choose from.</summary>
    /// <param name="value">What is chosen, or null.</param>
    /// <param name="text">What the field shows for a value. Leave it out to show the value itself.</param>
    /// <param name="isOpen">Whether it is open. Leave it out to let the component keep track itself.</param>
    [JavaScript("""
        headless.mount(headless.combobox(
            $.uniqueId(), value, isOpen ?? $.signal(false), $.signal(null), $.signal(null), text ?? String), $.effect, $.onCleanup)
        """)]
    public static Combobox Combobox(Signal<string?> value, Func<string, string>? text = null, Signal<bool>? isOpen = null) =>
        new(UniqueId(), value, text, isOpen ?? Signal(false));

    /// <summary>A short text about something, such as a button with only an icon.</summary>
    /// <param name="isOpen">Whether it is shown. Leave it out to let the component keep track itself.</param>
    [JavaScript("headless.mount(headless.tooltip($.uniqueId(), isOpen ?? $.signal(false)), $.effect, $.onCleanup)")]
    public static Tooltip Tooltip(Signal<bool>? isOpen = null) => new(UniqueId(), isOpen ?? Signal(false));

    /// <summary>Something that the user must finish or close before going on.</summary>
    /// <param name="isOpen">Whether it is open. Leave it out to let the component keep track itself.</param>
    /// <param name="isAlert">
    /// Whether it is a question that must be answered. A click outside doesn't close it, and <see cref="Dialog.Description"/>
    /// is read when it opens.
    /// </param>
    [JavaScript("headless.mount(headless.dialog($.uniqueId(), isOpen ?? $.signal(false), { isAlert }), $.effect, $.onCleanup)")]
    public static Dialog Dialog(Signal<bool>? isOpen = null, bool isAlert = false) =>
        new(UniqueId(), isOpen ?? Signal(false), isAlert);

    /// <summary>The columns that a table can be sorted by. The page does the sorting.</summary>
    /// <param name="column">The column that it is sorted by from the start.</param>
    /// <param name="isDescending">Whether it begins with the largest.</param>
    /// <param name="onChange">
    /// Runs with the column, and whether it begins with the largest, when the user chooses another order. It isn't needed
    /// if the page sorts by what is in <see cref="Sorting.Column"/>.
    /// </param>
    [JavaScript("""
        headless.sorting(
            $.signal(column === null ? null : { column, isDescending }), sort => onChange?.(sort.column, sort.isDescending))
        """)]
    public static Sorting Sorting(string? column = null, bool isDescending = false, Action<string, bool>? onChange = null) =>
        new(column, isDescending);

    /// <summary>A text that turns into a field when the user wants to change it, such as in a table.</summary>
    /// <param name="value">What the field begins with.</param>
    /// <param name="onSave">Runs with what is in the field, when the user has changed it.</param>
    [JavaScript("headless.mount(headless.editable($.uniqueId(), $.signal(false), value, onSave), $.effect, $.onCleanup)")]
    public static Editable Editable(Func<string> value, Action<string> onSave) => new(UniqueId());
}
