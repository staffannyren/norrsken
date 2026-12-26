import { batch, createEffect, createSignal, createUniqueId, onCleanup, onMount, type Accessor, type JSX } from 'solid-js'
import * as core from './headless.js'

// A function for each component. Spread what it returns on your own elements, as in <button {...menu.button}>.

// Solid doesn't let a dialog have tabindex.
type Attributes = Omit<JSX.HTMLAttributes<any>, 'tabindex' | 'tabIndex'>
type Part<P> = P extends core.Attributes ? Attributes
  : P extends (...args: infer A) => core.Attributes ? (...args: A) => Attributes
  : P
type Parts<C> = { [K in keyof C as K extends 'sync' | 'adopt' ? never : K]: Part<C[K]> }

export interface OpenOptions {
  /** Whether it is open. Leave it out to let the component keep track itself. */
  isOpen?: Accessor<boolean>
  defaultOpen?: boolean
  onOpenChange?: (isOpen: boolean) => void
}

export interface ValueOptions<T, V = T> {
  /** What is chosen. Leave it out to let the component keep track itself. */
  value?: Accessor<V>
  defaultValue?: NoInfer<V>
  onChange?: (value: T) => void
}

function createCell<T>(value: Accessor<T> | undefined, onChange: ((value: T) => void) | undefined, initial: T): core.Cell<T> {
  const [own, setOwn] = createSignal(initial)
  return {
    get value() {
      return (value ?? own)()
    },
    set value(next) {
      setOwn(() => next)
      onChange?.(next)
    },
  }
}

const createOpen = ({ isOpen, defaultOpen = false, onOpenChange }: OpenOptions) => createCell(isOpen, onOpenChange, defaultOpen)

/**
 * Listens to events on the elements themselves. Solid listens on the document, which Safari on iPhone doesn't tell about
 * clicks on everything.
 */
function listen(part: unknown) {
  if (typeof part !== 'object' || part === null) return part
  return Object.fromEntries(Object.entries(part).map(([name, value]) => typeof value === 'function'
    ? [`on:${name.slice(2).toLowerCase()}`, (event: Event) => batch(() => value(event))]
    : [name, value]))
}

function create<T extends object>(component: T & { sync?(): void | (() => void); adopt?(): void }): Parts<T> {
  if (component.sync) core.mount(component as T & { sync(): void }, createEffect, onCleanup)
  if (component.adopt) onMount(component.adopt)
  return new Proxy(component, {
    get(target, name) {
      const part: unknown = Reflect.get(target, name)
      return typeof part === 'function' ? (...args: unknown[]) => listen(batch(() => part(...args))) : listen(part)
    },
  }) as Parts<T>
}

/** Something that opens beside a button. */
export const createPopover = (options: OpenOptions = {}) =>
  create(core.popover(createUniqueId(), createOpen(options)))

/** A button with a list of things to do. */
export const createMenu = (options: OpenOptions = {}) =>
  create(core.menu(createUniqueId(), createOpen(options)))

/** A button that shows the chosen value and opens a list of others. */
export const createListbox = <T extends string>(options: OpenOptions & ValueOptions<T, T | null> = {}) =>
  create(core.listbox<T>(
    createUniqueId(),
    createCell<T | null>(options.value, options.onChange as (value: T | null) => void, options.defaultValue ?? null),
    createOpen(options)))

/** A field that searches among the values to choose from. Show the options that fit with what is in `query`. */
export const createCombobox = <T extends string>(
  options: OpenOptions & ValueOptions<T | null> & {
    /** What the field shows for a value. */
    text?: (value: T) => string
  } = {},
) =>
  create(core.combobox<T>(
    createUniqueId(),
    createCell<T | null>(options.value, options.onChange, options.defaultValue ?? null),
    createOpen(options),
    createCell<string | null>(undefined, undefined, null),
    createCell<string | null>(undefined, undefined, null),
    options.text ?? String))

/** A short text about something, such as a button with only an icon. */
export const createTooltip = (options: OpenOptions = {}) =>
  create(core.tooltip(createUniqueId(), createOpen(options)))

/** Something that the user must finish or close before going on. */
export const createDialog = (options: OpenOptions & Parameters<typeof core.dialog>[2] = {}) =>
  create(core.dialog(createUniqueId(), createOpen(options), options))

/** A button that shows and hides what comes after it. */
export const createDisclosure = (options: OpenOptions = {}) =>
  create(core.disclosure(createUniqueId(), createOpen(options)))

/** Tabs, where one panel is shown at a time. */
export const createTabs = <T extends string>(
  options: Parameters<typeof core.tabs>[2] & Omit<ValueOptions<T>, 'value' | 'defaultValue'>
    & ({ value: Accessor<T> } | { defaultValue: NoInfer<T> }),
) => {
  const { value, defaultValue } = options as ValueOptions<T>
  return create(core.tabs<T>(createUniqueId(), createCell<T>(value, options.onChange, defaultValue as T), options))
}

/** The columns that a table can be sorted by. Sort the list in `onChange`, or by what is in `column`. */
export const createSorting = <T extends string>(options: ValueOptions<core.Sort<T>, core.Sort<T> | null> = {}) =>
  create(core.sorting(createCell<core.Sort<T> | null>(
    options.value, options.onChange as (value: core.Sort<T> | null) => void, options.defaultValue ?? null)))

/** A text that turns into a field when the user wants to change it. */
export const createEditable = ({ value, onSave }: { value: Accessor<string>; onSave: (value: string) => void }) =>
  create(core.editable(createUniqueId(), createCell<boolean>(undefined, undefined, false), value, onSave))
