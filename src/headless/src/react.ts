import { useEffect, useId, useState, type HTMLAttributes } from 'react'
import * as core from './headless.js'

// A hook for each component. Spread what it returns on your own elements, as in <button {...menu.button}>.

type Part<P> = P extends core.Attributes ? HTMLAttributes<any>
  : P extends (...args: infer A) => core.Attributes ? (...args: A) => HTMLAttributes<any>
  : P
type Parts<C> = { [K in keyof C as K extends 'sync' | 'adopt' ? never : K]: Part<C[K]> }

export interface OpenOptions {
  /** Whether it is open. Leave it out to let the component keep track itself. */
  isOpen?: boolean
  defaultOpen?: boolean
  onOpenChange?: (isOpen: boolean) => void
}

export interface ValueOptions<T, V = T> {
  /** What is chosen. Leave it out to let the component keep track itself. */
  value?: V
  defaultValue?: NoInfer<V>
  onChange?: (value: T) => void
}

function useCell<T>(value: T | undefined, onChange: ((value: T) => void) | undefined, initial: T): core.Cell<T> {
  const [own, setOwn] = useState(initial)
  return {
    get value() {
      return value === undefined ? own : value
    },
    set value(next) {
      setOwn(next)
      onChange?.(next)
    },
  }
}

const useOpen = ({ isOpen, defaultOpen = false, onOpenChange }: OpenOptions) => useCell(isOpen, onOpenChange, defaultOpen)

/** Keeps the browser's popover in step with the state. */
function useSync<T extends { sync(): void; adopt(): void }>(isOpen: core.Cell<boolean>, component: T) {
  useEffect(() => component.sync(), [isOpen.value])
  useEffect(() => component.adopt(), [])
  return component
}

/** Something that opens beside a button. */
export function usePopover(options: OpenOptions = {}): Parts<ReturnType<typeof core.popover>> {
  const isOpen = useOpen(options)
  return useSync(isOpen, core.popover(useId(), isOpen))
}

/** A button with a list of things to do. */
export function useMenu(options: OpenOptions = {}): Parts<ReturnType<typeof core.menu>> {
  const isOpen = useOpen(options)
  return useSync(isOpen, core.menu(useId(), isOpen))
}

/** A button that shows the chosen value and opens a list of others. */
export function useListbox<T extends string>(
  options: OpenOptions & ValueOptions<T, T | null> = {},
): Parts<ReturnType<typeof core.listbox<T>>> {
  const isOpen = useOpen(options)
  const value = useCell<T | null>(options.value, options.onChange as (value: T | null) => void, options.defaultValue ?? null)
  return useSync(isOpen, core.listbox(useId(), value, isOpen))
}

/** A field that searches among the values to choose from. Show the options that fit with what is in `query`. */
export function useCombobox<T extends string>(
  options: OpenOptions & ValueOptions<T | null> & {
    /** What the field shows for a value. */
    text?: (value: T) => string
  } = {},
): Parts<ReturnType<typeof core.combobox<T>>> {
  const isOpen = useOpen(options)
  const value = useCell<T | null>(options.value, options.onChange, options.defaultValue ?? null)
  const typed = useCell<string | null>(undefined, undefined, null)
  const active = useCell<string | null>(undefined, undefined, null)
  const combobox = core.combobox(useId(), value, isOpen, typed, active, options.text ?? String)
  useEffect(() => combobox.sync(), [isOpen.value, typed.value])
  // React's name for the event when a field has a value.
  const { onInput: onChange, ...input } = combobox.input
  return Object.defineProperty(combobox, 'input', { value: { ...input, onChange } })
}

/** A short text about something, such as a button with only an icon. */
export function useTooltip(options: OpenOptions = {}): Parts<ReturnType<typeof core.tooltip>> {
  const isOpen = useOpen(options)
  const tooltip = core.tooltip(useId(), isOpen)
  useEffect(() => tooltip.sync(), [isOpen.value])
  return tooltip
}

/** Something that the user must finish or close before going on. */
export function useDialog(
  options: OpenOptions & Parameters<typeof core.dialog>[2] = {},
): Parts<ReturnType<typeof core.dialog>> {
  const isOpen = useOpen(options)
  const dialog = core.dialog(useId(), isOpen, options)
  useEffect(() => dialog.sync(), [isOpen.value])
  return dialog
}

/** A button that shows and hides what comes after it. */
export function useDisclosure(options: OpenOptions = {}): Parts<ReturnType<typeof core.disclosure>> {
  return core.disclosure(useId(), useOpen(options))
}

/** Tabs, where one panel is shown at a time. */
export function useTabs<T extends string>(
  options: Parameters<typeof core.tabs>[2] & Omit<ValueOptions<T>, 'value' | 'defaultValue'>
    & ({ value: T } | { defaultValue: NoInfer<T> }),
): Parts<ReturnType<typeof core.tabs<T>>> {
  const { value, defaultValue } = options as ValueOptions<T>
  return core.tabs(useId(), useCell<T>(value, options.onChange, (value ?? defaultValue)!), options)
}

/** The columns that a table can be sorted by. Sort the list in `onChange`, or by what is in `column`. */
export function useSorting<T extends string>(
  options: ValueOptions<core.Sort<T>, core.Sort<T> | null> = {},
): Parts<ReturnType<typeof core.sorting<T>>> {
  return core.sorting(
    useCell<core.Sort<T> | null>(
      options.value, options.onChange as (value: core.Sort<T> | null) => void, options.defaultValue ?? null),
  ) as Parts<ReturnType<typeof core.sorting<T>>>
}

/** A text that turns into a field when the user wants to change it. */
export function useEditable(
  { value, onSave }: { value: string; onSave: (value: string) => void },
): Parts<ReturnType<typeof core.editable>> {
  const isEditing = useCell<boolean>(undefined, undefined, false)
  const editable = core.editable(useId(), isEditing, () => value, onSave)
  useEffect(() => editable.sync(), [isEditing.value])
  return editable
}
