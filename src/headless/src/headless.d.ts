export type Cell<T> = {
    value: T;
};
export type Attributes = {
    [name: string]: string | number | boolean | undefined | ((event: any) => void);
};
/**
 * Keeps the page in step with the state, for a framework that itself knows what an effect has read.
 * @template {{ sync(): void | (() => void) }} T
 * @param {T} component
 * @param {(run: () => void) => void} effect
 * @param {(clean: () => void) => void} onCleanup
 */
export declare function mount<T extends {
    sync(): void | (() => void);
}>(component: T, effect: (run: () => void) => void, onCleanup: (clean: () => void) => void): T;
/**
 * Something that opens beside a button.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 */
export declare function popover(id: string, isOpen: Cell<boolean>): {
    open: () => void;
    close: () => void;
    isOpen: boolean;
    button: Attributes;
    panel: Attributes;
    sync(): void;
    adopt: () => void;
};
/**
 * A button with a list of things to do.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 */
export declare function menu(id: string, isOpen: Cell<boolean>): {
    open: () => void;
    close: () => void;
    isOpen: boolean;
    button: Attributes;
    list: Attributes;
    /** @returns {Attributes} */
    item: (isDisabled?: boolean) => Attributes;
    sync: () => void;
    adopt: () => void;
};
/**
 * A button that shows the chosen value and opens a list of others.
 * @template {string} T
 * @param {string} id
 * @param {Cell<T | null>} value
 * @param {Cell<boolean>} isOpen
 */
export declare function listbox<T extends string>(id: string, value: Cell<T | null>, isOpen: Cell<boolean>): {
    open: () => void;
    close: () => void;
    isOpen: boolean;
    label: Attributes;
    button: Attributes;
    list: Attributes;
    /**
     * @param {T} own
     * @returns {Attributes}
     */
    option: (own: T, isDisabled?: boolean) => Attributes;
    sync: () => void;
    adopt: () => void;
};
/**
 * A field that searches among the values to choose from. The app decides which options to show for what is written.
 * @template {string} T
 * @param {string} id
 * @param {Cell<T | null>} value
 * @param {Cell<boolean>} isOpen
 * @param {Cell<string | null>} typed What the user has written since the last choice.
 * @param {Cell<string | null>} active The value of the option that Enter chooses.
 * @param {(value: T) => string} text What the field shows for a value.
 */
export declare function combobox<T extends string>(id: string, value: Cell<T | null>, isOpen: Cell<boolean>, typed: Cell<string | null>, active: Cell<string | null>, text: (value: T) => string): {
    open: () => void;
    close: () => void;
    readonly isOpen: boolean;
    /** What the user is searching for. Empty when the field shows the chosen value. */
    readonly query: string;
    /** @returns {Attributes} */
    readonly label: Attributes;
    /** @returns {Attributes} */
    readonly input: Attributes;
    /** @returns {Attributes} */
    readonly button: Attributes;
    /** @returns {Attributes} */
    readonly list: Attributes;
    /**
     * @param {T} own
     * @returns {Attributes}
     */
    option: (own: T, isDisabled?: boolean) => Attributes;
    sync(): (() => void) | undefined;
};
/**
 * A short text about something, such as a button with only an icon.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 */
export declare function tooltip(id: string, isOpen: Cell<boolean>): {
    readonly isOpen: boolean;
    /** @returns {Attributes} */
    readonly trigger: Attributes;
    /** @returns {Attributes} */
    readonly tip: Attributes;
    sync(): (() => void) | undefined;
};
/**
 * Something that the user must finish or close before going on.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 * @param {{ isAlert?: boolean }} options An alert is a question that must be answered, so a click outside doesn't close it.
 */
export declare function dialog(id: string, isOpen: Cell<boolean>, { isAlert }?: {
    isAlert?: boolean;
}): {
    open: () => void;
    close: () => void;
    isOpen: boolean;
    openButton: Attributes;
    element: Attributes;
    title: Attributes;
    description: Attributes;
    closeButton: Attributes;
    sync(): void;
};
/**
 * A button that shows and hides what comes after it.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 */
export declare function disclosure(id: string, isOpen: Cell<boolean>): {
    open: () => void;
    close: () => void;
    isOpen: boolean;
    button: Attributes;
    panel: Attributes;
};
/**
 * Tabs, where one panel is shown at a time.
 * @template {string} T
 * @param {string} id
 * @param {Cell<T>} value The value of the tab that is shown.
 * @param {{ isVertical?: boolean }} options
 */
export declare function tabs<T extends string>(id: string, value: Cell<T>, { isVertical }?: {
    isVertical?: boolean;
}): {
    /** @returns {Attributes} */
    readonly list: Attributes;
    /**
     * @param {T} own
     * @returns {Attributes}
     */
    tab: (own: T, isDisabled?: boolean) => Attributes;
    /**
     * @param {T} own
     * @returns {Attributes}
     */
    panel: (own: T) => Attributes;
};
export type Sort<T extends string> = {
    column: T;
    isDescending: boolean;
};
/**
 * @template {string} T
 * @typedef {{ column: T, isDescending: boolean }} Sort
 */
/**
 * The columns that a table can be sorted by. The app does the sorting.
 * @template {string} T
 * @param {Cell<Sort<T> | null>} sort
 * @param {(sort: Sort<T>) => void} [onChange] For a framework where the cell itself doesn't tell about changes.
 */
export declare function sorting<T extends string>(sort: Cell<Sort<T> | null>, onChange?: (sort: Sort<T>) => void): {
    readonly column: T | null;
    readonly isDescending: boolean;
    /**
     * @param {T} column
     * @returns {Attributes}
     */
    header: (column: T) => Attributes;
    /**
     * @param {T} column
     * @returns {Attributes}
     */
    button: (column: T) => Attributes;
};
/**
 * A text that turns into a field when the user wants to change it, such as in a table.
 * @param {string} id
 * @param {Cell<boolean>} isEditing
 * @param {() => string} value What the field begins with.
 * @param {(value: string) => void} save
 */
export declare function editable(id: string, isEditing: Cell<boolean>, value: () => string, save: (value: string) => void): {
    edit: () => void;
    readonly isEditing: boolean;
    /** @returns {Attributes} */
    readonly button: Attributes;
    /** @returns {Attributes} */
    readonly input: Attributes;
    sync(): void;
};
