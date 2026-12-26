// What the components do, the same in React, SolidJS and Glimt.
//
// A function here is given an id and the state, and returns what each part of the component needs: attributes and event
// handlers, with names as in React. Parts find each other by id, so nothing has to be registered. Only containers and
// buttons have handlers, so that an item can have its own.
//
// The browser does as much as possible: popovers and dialogs are its own, and so is closing them with Escape.
// The C# in Norrsken.Glimt.Headless writes the same attributes on the server, so the two must be changed together.

/**
 * State that the framework keeps. In React it has its old value until the page has been rendered again.
 * @template T
 * @typedef {{ value: T }} Cell
 */

/** @typedef {{ [name: string]: string | number | boolean | undefined | ((event: any) => void) }} Attributes */

const byId = (/** @type {string} */ id) => document.getElementById(id)

/**
 * @template T
 * @param {Cell<T>} cell
 * @param {T} value
 */
function set(cell, value) {
  if (cell.value !== value) cell.value = value
}

/** A value as a part of an id, which can't have spaces. Written as Uri.EscapeDataString does it. */
const escape = (/** @type {string} */ value) =>
  encodeURIComponent(value).replace(/[!'()*]/g, c => `%${c.charCodeAt(0).toString(16).toUpperCase()}`)

// ---- Items

/**
 * The items that can be chosen, in the order they are on the page.
 * @param {Element | null} container
 * @param {string} role
 */
const itemsIn = (container, role) =>
  /** @type {HTMLElement[]} */ ([...container?.querySelectorAll(`[role=${role}]`) ?? []])
    .filter(item => !isDisabled(item) && item.getClientRects().length > 0)

const isDisabled = (/** @type {Element} */ item) => item.getAttribute('aria-disabled') === 'true'

/**
 * The item that something happened in, if it can be chosen.
 * @param {any} event
 * @param {string} role
 * @returns {HTMLElement | null}
 */
function itemOf(event, role) {
  const item = event.target.closest(`[role=${role}]`)
  return item && !isDisabled(item) ? item : null
}

/**
 * Where a key leads, if it leads somewhere.
 * @param {HTMLElement[]} items
 * @param {Element | null} current
 * @param {string} key
 * @param {string} back
 * @param {string} forward
 */
function step(items, current, key, back, forward) {
  const at = items.findIndex(i => i === current)
  switch (key) {
    case 'Home': return items[0]
    case 'End': return items.at(-1)
    case forward: return items[(at + 1) % items.length]
    case back: return items.at(Math.max(at, 0) - 1)
  }
}

/** What the user has written to find an item, and when. */
let search = { text: '', time: -Infinity }

/**
 * The item that starts with what the user writes. The same letter again goes to the next one that starts with it.
 * @param {HTMLElement[]} items
 * @param {Element | null} current
 * @param {KeyboardEvent} event
 */
function find(items, current, event) {
  if (event.key.length !== 1 || event.ctrlKey || event.metaKey || event.altKey) return
  const text = searchWith(event)
  search = { text, time: event.timeStamp }
  const isRepeated = [...text].every(c => c === text[0])
  const wanted = isRepeated ? text[0] : text
  const start = Math.max(items.findIndex(i => i === current) + (isRepeated ? 1 : 0), 0)
  return [...items.slice(start), ...items.slice(0, start)]
    .find(i => startsWith(i, wanted))
}

/** What the user is looking for when this key is added. After a pause it is something new. */
const searchWith = (/** @type {KeyboardEvent} */ event) =>
  (event.timeStamp - search.time < 700 ? search.text : '') + event.key.toLowerCase()

const startsWith = (/** @type {HTMLElement} */ item, /** @type {string} */ text) =>
  item.textContent.trim().toLowerCase().startsWith(text)

// ---- Popovers

const isShown = (/** @type {Element} */ popover) => popover.matches(':popover-open')

/** Popovers that the page has taken over, and fields that have got their value. */
const known = new WeakSet()

/**
 * Shows or hides a popover, when the state says something else than the browser.
 * @param {HTMLElement | null} popover
 * @param {HTMLElement | null} source What it belongs to, and is placed beside.
 * @param {boolean} show
 * @returns Whether it was done.
 */
function toggle(popover, source, show) {
  if (!popover) return false
  // The browser itself opens a popover for a click that comes before the page is taken over. Then it stays open.
  const wasKnown = known.has(popover)
  known.add(popover)
  if (isShown(popover) === show || (!show && !wasKnown)) return false
  if (show) {
    popover.showPopover(source ? { source } : {})
    if (source && !CSS.supports('position-area', 'bottom')) place(popover, source)
  } else popover.hidePopover()
  return true
}

/**
 * Puts a popover beside its source in browsers without anchor positioning in CSS.
 * @param {HTMLElement} popover
 * @param {HTMLElement} source
 */
function place(popover, source) {
  const { left, top, bottom } = source.getBoundingClientRect()
  const { offsetWidth: width, offsetHeight: height } = popover
  const isBelow = bottom + height <= innerHeight || top < height
  Object.assign(popover.style, {
    position: 'fixed',
    inset: 'auto',
    margin: '0',
    left: `${Math.max(Math.min(left, document.documentElement.clientWidth - width), 0)}px`,
    top: `${isBelow ? bottom : top - height}px`,
  })
}

/**
 * Moves the focus from a closed popover, unless the user already has moved it.
 * @param {HTMLElement} popover
 * @param {HTMLElement | null} source
 */
function giveBackFocus(popover, source) {
  const active = document.activeElement
  if (!active || active === document.body || popover.contains(active)) source?.focus({ preventScroll: true })
}

/**
 * Keeps the page in step with the state, for a framework that itself knows what an effect has read.
 * @template {{ sync(): void | (() => void) }} T
 * @param {T} component
 * @param {(run: () => void) => void} effect
 * @param {(clean: () => void) => void} onCleanup
 */
export function mount(component, effect, onCleanup) {
  effect(() => {
    const clean = component.sync()
    if (clean) onCleanup(clean)
  })
  return component
}

/** @param {Cell<boolean>} isOpen */
const actions = isOpen => ({
  open: () => set(isOpen, true),
  close: () => set(isOpen, false),
})

/**
 * The button that opens a popover. The browser opens it too, until the page is taken over.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 * @returns {Attributes}
 */
const popoverButton = (id, isOpen) => ({
  id: `${id}-button`,
  type: 'button',
  popoverTarget: id,
  'aria-expanded': String(isOpen.value),
  'aria-controls': id,
  onClick(event) {
    event.preventDefault()
    isOpen.value = !isOpen.value
  },
})

/**
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 * @returns {Attributes}
 */
const popoverPanel = (id, isOpen) => ({
  id,
  popover: 'auto',
  onToggle({ currentTarget }) {
    // The browser closes it on Escape and on clicks outside.
    set(isOpen, isShown(currentTarget))
    if (!isShown(currentTarget)) giveBackFocus(currentTarget, byId(`${id}-button`))
  },
})

/**
 * Shows or hides the popover of a button, and says if it is there and open.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 */
function syncPopover(id, isOpen) {
  const panel = byId(id)
  const button = byId(`${id}-button`)
  if (toggle(panel, button, isOpen.value) && panel && !isOpen.value) giveBackFocus(panel, button)
  return panel && isOpen.value ? panel : null
}

/**
 * Tells the state that the browser opened a popover before the page was taken over. React and SolidJS need it, since they
 * don't do early clicks again.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 */
function adoptPopover(id, isOpen) {
  const panel = byId(id)
  if (panel && isShown(panel)) set(isOpen, true)
}

/**
 * Something that opens beside a button.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 */
export function popover(id, isOpen) {
  return {
    ...actions(isOpen),
    get isOpen() { return isOpen.value },
    get button() { return popoverButton(id, isOpen) },
    get panel() { return popoverPanel(id, isOpen) },
    sync() { syncPopover(id, isOpen) },
    adopt: () => adoptPopover(id, isOpen),
  }
}

// ---- Menus and lists

/** Whether the next list to open is entered from its end. */
let fromEnd = false

/**
 * A popover with items, where the focus is on the current item.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 * @param {string} role The role of the items.
 * @param {(item: HTMLElement) => void} choose
 * @param {(items: HTMLElement[]) => HTMLElement | undefined} start The item to begin at.
 */
function list(id, isOpen, role, choose, start) {
  const focus = (/** @type {HTMLElement | null | undefined} */ item) => {
    item?.focus({ preventScroll: true })
    item?.scrollIntoView({ block: 'nearest' })
  }
  return {
    /** @returns {Attributes} */
    button: () => ({
      ...popoverButton(id, isOpen),
      onKeyDown(event) {
        if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return
        event.preventDefault()
        fromEnd = event.key === 'ArrowUp'
        set(isOpen, true)
      },
    }),

    /** @returns {Attributes} */
    panel: () => ({
      ...popoverPanel(id, isOpen),
      tabIndex: -1,
      onKeyDown(event) {
        const current = itemOf(event, role)
        const items = itemsIn(event.currentTarget, role)
        if (event.key === 'Tab') {
          // Goes on from the button, and not from the end of the page.
          if (event.shiftKey) event.preventDefault()
          byId(`${id}-button`)?.focus()
          isOpen.value = false
        } else if (event.key === 'Enter' || (event.key === ' ' && !items.some(i => startsWith(i, searchWith(event))))) {
          // Space chooses, unless it is written as a part of a name.
          event.preventDefault()
          current?.click()
        } else {
          const next = step(items, current, event.key, 'ArrowUp', 'ArrowDown') ?? find(items, current, event)
          if (next) event.preventDefault()
          focus(next)
        }
      },
      onClick(event) {
        const item = itemOf(event, role)
        if (!item) return
        choose(item)
        isOpen.value = false
      },
      onPointerMove(event) {
        if (event.pointerType === 'mouse') itemOf(event, role)?.focus({ preventScroll: true })
      },
    }),

    sync() {
      const panel = syncPopover(id, isOpen)
      if (!panel || panel.contains(document.activeElement)) return
      const items = itemsIn(panel, role)
      focus(start(items) ?? items.at(fromEnd ? -1 : 0) ?? panel)
      fromEnd = false
    },
  }
}

/**
 * A button with a list of things to do.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 */
export function menu(id, isOpen) {
  const { button, panel, sync } = list(id, isOpen, 'menuitem', () => {}, () => undefined)
  return {
    ...actions(isOpen),
    get isOpen() { return isOpen.value },
    /** @returns {Attributes} */
    get button() { return { ...button(), 'aria-haspopup': 'menu' } },
    /** @returns {Attributes} */
    get list() { return { ...panel(), role: 'menu', 'aria-labelledby': `${id}-button` } },
    /** @returns {Attributes} */
    item: (isDisabled = false) => ({ role: 'menuitem', tabIndex: -1, ...disabled(isDisabled) }),
    sync,
    adopt: () => adoptPopover(id, isOpen),
  }
}

/** Both, since only a button can be disabled in HTML. */
const disabled = (/** @type {boolean} */ isDisabled) =>
  isDisabled ? { disabled: true, 'aria-disabled': 'true' } : {}

/**
 * A button that shows the chosen value and opens a list of others.
 * @template {string} T
 * @param {string} id
 * @param {Cell<T | null>} value
 * @param {Cell<boolean>} isOpen
 */
export function listbox(id, value, isOpen) {
  const { button, panel, sync } = list(id, isOpen, 'option',
    option => set(value, /** @type {T} */ (option.dataset.value)),
    options => options.find(o => o.dataset.value === value.value))
  return {
    ...actions(isOpen),
    get isOpen() { return isOpen.value },
    /** @returns {Attributes} */
    get label() { return { id: `${id}-label`, htmlFor: `${id}-button` } },
    /** @returns {Attributes} */
    get button() { return { ...button(), 'aria-haspopup': 'listbox', 'aria-labelledby': `${id}-label ${id}-button` } },
    /** @returns {Attributes} */
    get list() { return { ...panel(), role: 'listbox', 'aria-labelledby': `${id}-label` } },
    /**
     * @param {T} own
     * @returns {Attributes}
     */
    option: (own, isDisabled = false) => ({
      role: 'option',
      tabIndex: -1,
      'aria-selected': String(value.value === own),
      'data-value': own,
      ...disabled(isDisabled),
    }),
    sync,
    adopt: () => adoptPopover(id, isOpen),
  }
}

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
export function combobox(id, value, isOpen, typed, active, text) {
  const input = () => byId(`${id}-input`)
  const optionId = (/** @type {string} */ own) => `${id}-option-${escape(own)}`
  // The page knows which option is active before React's state does.
  const activeOption = () => byId(input()?.getAttribute('aria-activedescendant') || ' ')

  const open = () => {
    set(active, value.value)
    set(isOpen, true)
  }
  const close = () => {
    set(isOpen, false)
    set(typed, null)
    set(active, null)
  }
  const choose = (/** @type {HTMLElement} */ option) => {
    set(value, /** @type {T} */ (option.dataset.value))
    close()
  }

  return {
    open,
    close,
    get isOpen() { return isOpen.value },
    /** What the user is searching for. Empty when the field shows the chosen value. */
    get query() { return typed.value ?? '' },
    /** @returns {Attributes} */
    get label() { return { id: `${id}-label`, htmlFor: `${id}-input` } },
    /** @returns {Attributes} */
    get input() {
      return {
        id: `${id}-input`,
        role: 'combobox',
        autoComplete: 'off',
        value: typed.value ?? (value.value === null ? '' : text(value.value)),
        'aria-autocomplete': 'list',
        'aria-expanded': String(isOpen.value),
        'aria-controls': id,
        'aria-activedescendant': isOpen.value && active.value !== null ? optionId(active.value) : undefined,
        onInput(event) {
          const written = event.currentTarget.value
          set(typed, written)
          set(active, null)
          set(isOpen, true)
          if (written === '') set(value, null)
        },
        onKeyDown(event) {
          // Enter also ends a word in for example Japanese.
          if ((event.nativeEvent ?? event).isComposing) return
          const current = activeOption()
          if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
            event.preventDefault()
            if (!isOpen.value) return open()
            const next = step(itemsIn(byId(id), 'option'), current, event.key, 'ArrowUp', 'ArrowDown')
            set(active, next?.dataset.value ?? null)
            next?.scrollIntoView({ block: 'nearest' })
          } else if (event.key === 'Enter' && isOpen.value && current) {
            event.preventDefault()
            choose(current)
          } else if (event.key === 'Escape' && isOpen.value) {
            event.preventDefault()
            close()
          }
        },
        onBlur: close,
      }
    },
    /** @returns {Attributes} */
    get button() {
      return {
        type: 'button',
        tabIndex: -1,
        'aria-expanded': String(isOpen.value),
        'aria-controls': id,
        onMouseDown: keepFocus,
        onClick() {
          input()?.focus()
          if (isOpen.value) close()
          else open()
        },
      }
    },
    /** @returns {Attributes} */
    get list() {
      return {
        id,
        role: 'listbox',
        popover: 'manual',
        'aria-labelledby': `${id}-label`,
        onMouseDown: keepFocus,
        onClick(event) {
          const option = itemOf(event, 'option')
          if (option) choose(option)
        },
        onPointerMove(event) {
          const option = itemOf(event, 'option')
          if (event.pointerType === 'mouse' && option) set(active, option.dataset.value ?? null)
        },
      }
    },
    /**
     * @param {T} own
     * @returns {Attributes}
     */
    option: (own, isDisabled = false) => ({
      id: optionId(own),
      role: 'option',
      'aria-selected': String(value.value === own),
      'data-value': own,
      'data-active': isOpen.value && active.value === own ? '' : undefined,
      ...disabled(isDisabled),
    }),
    sync() {
      const panel = byId(id)
      const isCleared = typed.value === ''
      toggle(panel, input(), isOpen.value)
      if (!panel || !isOpen.value) return
      // Something is always active, so that Enter chooses it. The options may come later, or be others.
      const activate = () => {
        const current = activeOption() ?? (isCleared ? undefined : itemsIn(panel, 'option')[0])
        if (current?.dataset.value !== undefined && current !== activeOption()) active.value = current.dataset.value
        current?.scrollIntoView({ block: 'nearest' })
      }
      activate()
      const observer = new MutationObserver(activate)
      observer.observe(panel, { childList: true, subtree: true })
      return () => observer.disconnect()
    },
  }
}

const keepFocus = (/** @type {Event} */ event) => event.preventDefault()

// ---- Tooltips

/** The tooltip that is shown. There is never more than one. */
let shown = { id: '', hide() {} }
let timer = 0
let hiddenAt = -Infinity

/**
 * A short text about something, such as a button with only an icon.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 */
export function tooltip(id, isOpen) {
  const show = () => {
    clearTimeout(timer)
    if (shown.id !== id) shown.hide()
    shown = { id, hide }
    isOpen.value = true
  }
  const hide = () => {
    clearTimeout(timer)
    if (shown.id === id) {
      shown = { id: '', hide() {} }
      hiddenAt = performance.now()
    }
    isOpen.value = false
  }
  const after = (/** @type {number} */ delay, /** @type {() => void} */ run) => {
    clearTimeout(timer)
    timer = setTimeout(run, delay)
  }
  // There is time to move the pointer to the text.
  const hideSoon = () => after(150, hide)

  return {
    get isOpen() { return isOpen.value },
    /** @returns {Attributes} */
    get trigger() {
      return {
        id: `${id}-trigger`,
        'aria-describedby': id,
        onPointerEnter(event) {
          if (event.pointerType !== 'mouse') return
          const isNext = shown.id || performance.now() - hiddenAt < 300
          after(isNext ? 0 : 500, show)
        },
        onPointerLeave: hideSoon,
        onPointerDown: hide,
        onFocus(event) {
          if (event.currentTarget.matches(':focus-visible')) show()
        },
        onBlur: hide,
      }
    },
    /** @returns {Attributes} */
    get tip() {
      return {
        id,
        role: 'tooltip',
        // Browsers that don't have hint yet take it as manual.
        popover: 'hint',
        onPointerEnter: () => clearTimeout(timer),
        onPointerLeave: hideSoon,
        onToggle: event => set(isOpen, isShown(event.currentTarget)),
      }
    },
    sync() {
      toggle(byId(id), byId(`${id}-trigger`), isOpen.value)
      if (!isOpen.value) return
      const onKeyDown = (/** @type {KeyboardEvent} */ event) => {
        if (event.key !== 'Escape') return
        event.preventDefault()
        hide()
      }
      document.addEventListener('keydown', onKeyDown, true)
      return () => document.removeEventListener('keydown', onKeyDown, true)
    },
  }
}

// ---- Dialogs

/**
 * Something that the user must finish or close before going on.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 * @param {{ isAlert?: boolean }} options An alert is a question that must be answered, so a click outside doesn't close it.
 */
export function dialog(id, isOpen, { isAlert = false } = {}) {
  return {
    ...actions(isOpen),
    get isOpen() { return isOpen.value },
    /** @returns {Attributes} */
    get openButton() { return { type: 'button', 'aria-haspopup': 'dialog', onClick: () => set(isOpen, true) } },
    /** @returns {Attributes} */
    get element() {
      return {
        id,
        role: isAlert ? 'alertdialog' : undefined,
        closedby: isAlert ? 'closerequest' : 'any',
        'aria-labelledby': `${id}-title`,
        'aria-describedby': isAlert ? `${id}-description` : undefined,
        onCancel(event) {
          // A file field in the dialog has an event with the same name.
          if (event.target !== event.currentTarget) return
          event.preventDefault()
          set(isOpen, false)
        },
        onClose(event) {
          if (event.target === event.currentTarget) set(isOpen, false)
        },
        onMouseDown(event) {
          // Newer browsers do this themselves, because of closedby.
          const { currentTarget: dialog, target, clientX: x, clientY: y } = event
          if (isAlert || target !== dialog || 'closedBy' in dialog) return
          const { left, right, top, bottom } = dialog.getBoundingClientRect()
          if (x >= left && x <= right && y >= top && y <= bottom) return
          // Otherwise the click takes the focus from what gets it back.
          event.preventDefault()
          set(isOpen, false)
        },
      }
    },
    /** @returns {Attributes} */
    get title() { return { id: `${id}-title` } },
    /** @returns {Attributes} */
    get description() { return { id: `${id}-description` } },
    /** @returns {Attributes} */
    get closeButton() { return { type: 'button', onClick: () => set(isOpen, false) } },
    sync() {
      const dialog = /** @type {HTMLDialogElement | null} */ (byId(id))
      if (!dialog || dialog.open === isOpen.value) return
      if (!isOpen.value) return dialog.close()
      // A menu closes when a dialog opens. The focus then comes back to the menu's button, which is still there.
      const popover = document.activeElement?.closest('[popover]')
      if (popover && !popover.contains(dialog)) byId(`${popover.id}-button`)?.focus()
      dialog.showModal()
    },
  }
}

// ---- What is in the page itself

/**
 * A button that shows and hides what comes after it.
 * @param {string} id
 * @param {Cell<boolean>} isOpen
 */
export function disclosure(id, isOpen) {
  return {
    ...actions(isOpen),
    get isOpen() { return isOpen.value },
    /** @returns {Attributes} */
    get button() {
      return {
        id: `${id}-button`,
        type: 'button',
        'aria-expanded': String(isOpen.value),
        'aria-controls': id,
        onClick() { isOpen.value = !isOpen.value },
      }
    },
    /** @returns {Attributes} */
    get panel() { return { id, hidden: !isOpen.value } },
  }
}

/**
 * Tabs, where one panel is shown at a time.
 * @template {string} T
 * @param {string} id
 * @param {Cell<T>} value The value of the tab that is shown.
 * @param {{ isVertical?: boolean }} options
 */
export function tabs(id, value, { isVertical = false } = {}) {
  const show = (/** @type {HTMLElement | null | undefined} */ tab) => {
    if (tab) set(value, /** @type {T} */ (tab.dataset.value))
  }
  return {
    /** @returns {Attributes} */
    get list() {
      return {
        role: 'tablist',
        'aria-orientation': isVertical ? 'vertical' : undefined,
        onClick: event => show(itemOf(event, 'tab')),
        onKeyDown(event) {
          const isReversed = !isVertical && getComputedStyle(event.currentTarget).direction === 'rtl'
          const [back, forward] = isVertical ? ['ArrowUp', 'ArrowDown'] : ['ArrowLeft', 'ArrowRight']
          const next = step(itemsIn(event.currentTarget, 'tab'), itemOf(event, 'tab'), event.key,
            isReversed ? forward : back, isReversed ? back : forward)
          if (!next) return
          event.preventDefault()
          next.focus()
          show(next)
        },
      }
    },
    /**
     * @param {T} own
     * @returns {Attributes}
     */
    tab: (own, isDisabled = false) => ({
      id: `${id}-tab-${escape(own)}`,
      type: 'button',
      role: 'tab',
      tabIndex: value.value === own ? 0 : -1,
      'aria-selected': String(value.value === own),
      'aria-controls': `${id}-panel-${escape(own)}`,
      'data-value': own,
      ...disabled(isDisabled),
    }),
    /**
     * @param {T} own
     * @returns {Attributes}
     */
    panel: own => ({
      id: `${id}-panel-${escape(own)}`,
      role: 'tabpanel',
      tabIndex: 0,
      'aria-labelledby': `${id}-tab-${escape(own)}`,
      hidden: value.value !== own,
    }),
  }
}

// ---- Tables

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
export function sorting(sort, onChange) {
  const isSorted = (/** @type {T} */ column) => sort.value?.column === column
  return {
    get column() { return sort.value?.column ?? null },
    get isDescending() { return sort.value?.isDescending ?? false },
    /**
     * @param {T} column
     * @returns {Attributes}
     */
    header: column => ({
      scope: 'col',
      'aria-sort': isSorted(column) ? sort.value?.isDescending ? 'descending' : 'ascending' : undefined,
    }),
    /**
     * @param {T} column
     * @returns {Attributes}
     */
    button: column => ({
      type: 'button',
      onClick() {
        const next = { column, isDescending: isSorted(column) && !sort.value?.isDescending }
        sort.value = next
        onChange?.(next)
      },
    }),
  }
}

/** What was edited last, when it was finished with the keyboard. Its button gets the focus. */
let finished = ''

/**
 * A text that turns into a field when the user wants to change it, such as in a table.
 * @param {string} id
 * @param {Cell<boolean>} isEditing
 * @param {() => string} value What the field begins with.
 * @param {(value: string) => void} save
 */
export function editable(id, isEditing, value, save) {
  const finish = (/** @type {HTMLInputElement} */ input) => {
    if (input.value !== value()) save(input.value)
    isEditing.value = false
  }
  return {
    edit: () => set(isEditing, true),
    get isEditing() { return isEditing.value },
    /** @returns {Attributes} */
    get button() { return { id: `${id}-button`, type: 'button', onClick: () => set(isEditing, true) } },
    /** @returns {Attributes} */
    get input() {
      return {
        id,
        autoComplete: 'off',
        enterKeyHint: 'done',
        onKeyDown(event) {
          // Enter also ends a word in for example Japanese.
          if ((event.nativeEvent ?? event).isComposing || (event.key !== 'Enter' && event.key !== 'Escape')) return
          // Otherwise they send the form or close the dialog that the field is in.
          event.preventDefault()
          const input = event.currentTarget
          if (event.key === 'Enter' && !input.reportValidity()) return
          finished = id
          if (event.key === 'Enter') finish(input)
          else isEditing.value = false
        },
        onBlur({ currentTarget: input }) {
          // It also comes when the field is removed, and when the user goes to another window.
          if (finished === id || document.activeElement === input) return
          if (input.checkValidity()) finish(input)
        },
      }
    },
    sync() {
      if (isEditing.value) {
        const input = /** @type {HTMLInputElement | null} */ (byId(id))
        if (!input || known.has(input)) return
        known.add(input)
        input.value = value()
        input.focus()
        input.select?.()
      } else if (finished === id) {
        finished = ''
        byId(`${id}-button`)?.focus()
      }
    },
  }
}
