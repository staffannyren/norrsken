// Signals: values that know who has read them. Reading one while something runs makes it run again when the value changes.

const Clean = 0
/** Something further up has changed, but perhaps not what this one reads. */
const Check = 1
const Dirty = 2

let observer
let owner
let batches = 0
let flushing = false
let created = 0
let queue = []

/** Something that is computed from sources: a memo, or an effect when nothing reads it. */
class Computation {
  value
  observers
  sources = new Set()
  owned = []
  cleanups = []
  state = Dirty
  disposed = false
  /** What surrounds comes first, since it may remove what is in it. */
  order = created++

  /** @param isLate Whether it waits until the page has been updated. */
  constructor(compute, isEffect, isLate = false) {
    this.compute = compute
    this.isEffect = isEffect
    this.isLate = isLate
  }

  mark(state) {
    const before = this.state
    if (before >= state) return
    this.state = state
    if (before !== Clean) return
    if (this.isEffect) queue.push(this)
    else this.observers?.forEach(o => o.mark(Check))
  }

  refresh() {
    if (this.state === Check) {
      for (const source of this.sources) {
        if (source instanceof Computation) source.refresh()
        if (this.state === Dirty) break
      }
      if (this.state === Check) this.state = Clean
    }
    if (this.state === Dirty) this.run()
  }

  run() {
    this.reset()
    this.state = Clean
    const value = runWith(this, this, this.compute)
    if (value === this.value && !this.isEffect) return
    this.value = value
    this.observers?.forEach(o => o.mark(Dirty))
  }

  reset() {
    for (const source of this.sources) source.observers.delete(this)
    this.sources.clear()
    release(this)
  }

  dispose() {
    this.disposed = true
    this.reset()
  }
}

function release(owner) {
  const { owned, cleanups } = owner
  owner.owned = []
  owner.cleanups = []
  for (const child of owned) child.dispose()
  for (const cleanup of cleanups) untrack(cleanup)
}

function runWith (newOwner, newObserver, run) {
  const before = [owner, observer]
  owner = newOwner
  observer = newObserver
  try {
    return run()
  } finally {
    ;[owner, observer] = before
  }
}

function track(source) {
  if (!observer || observer.sources.has(source)) return
  observer.sources.add(source)
  ;(source.observers ??= new Set()).add(observer)
}

function flush() {
  if (flushing) return
  flushing = true
  const errors = []
  try {
    for (let rounds = 0; queue.length > 0; rounds++) {
      if (rounds > 1000) throw new Error('An effect keeps changing a signal that it reads itself.')
      const late = queue.every(e => e.isLate)
      const effects = queue.filter(e => e.isLate === late).sort((a, b) => a.order - b.order)
      queue = queue.filter(e => e.isLate !== late)
      for (const effect of effects) {
        if (effect.disposed) continue
        try {
          effect.refresh()
        } catch (error) {
          errors.push(error)
        }
      }
    }
  } finally {
    queue = []
    flushing = false
  }
  if (errors.length > 0) throw errors[0]
}

export class Signal {
  observers
  #value

  constructor(value) {
    this.#value = value
  }

  get value() {
    track(this)
    return this.#value
  }

  set value(value) {
    if (value === this.#value) return
    this.#value = value
    this.observers?.forEach(o => o.mark(Dirty))
    if (batches === 0) flush()
  }
}

export class Memo {
           #computation

  constructor(compute) {
    this.#computation = new Computation(compute, false)
    owner?.owned.push(this.#computation)
    this.#computation.refresh()
  }

  get value() {
    this.#computation.refresh()
    track(this.#computation)
    return this.#computation.value
  }
}

export const signal = value => new Signal(value)
export const memo = compute => new Memo(compute)

/** Runs at once, and again when a signal that it read has changed. */
export function bind(run) {
  const effect = new Computation(run, true)
  effect.refresh()
  // Most of a page never changes, and needs nothing more.
  if (effect.sources.size > 0 || effect.owned.length > 0 || effect.cleanups.length > 0) owner?.owned.push(effect)
}

/** Runs when the page is in place, and again when a signal that it read has changed and the page shows it. */
export function effect(run) {
  const effect = new Computation(run, true, true)
  owner?.owned.push(effect)
  queue.push(effect)
  if (batches === 0) flush()
}

/** An effect that waits. What it waits for is canceled when it runs again or the view is removed. */
export const effectAsync = run => effect(() => {
  const controller = new AbortController()
  onCleanup(() => controller.abort())
  run(controller.signal).catch(error => {
    if (!controller.signal.aborted) throw error
  })
})

export const onCleanup = cleanup => void owner?.cleanups.push(cleanup)

export const untrack = run => runWith(owner, undefined, run)

/** Makes several changes, and updates the page once. */
export function batch(change) {
  batches++
  try {
    return change()
  } finally {
    if (--batches === 0) flush()
  }
}

/** Runs something that lives until the returned function is called. */
export function root(run) {
  const scope = { owned: [], cleanups: [] }
  return [runWith(scope, undefined, run), () => release(scope)]
}

// Makes the page's elements, or takes over the ones that the server has sent. Server.cs writes the same HTML.
//
// A hole that shares its element with something else is between the comments <!--$--> and <!--/-->. So is a row in a list,
// unless it is one element. Both sides go through a page in the same order, so that UniqueId gives the same ids.

class Markup {
  constructor(template, holes) {
    this.template = template
    this.holes = holes
  }
}

class Component {
  constructor(render) {
    this.render = render
  }
}

class List {
  constructor(items, render) {
    this.items = items
    this.render = render
  }
}

class Title {
  constructor(children) {
    this.children = children
  }
}

/**
 * A piece of markup, without what is in its holes. The elements are made the first time they are needed.
 * @param bindings How the holes are used: the way to a node, the kind, which hole and the name of the attribute or event.
 * For a class attribute the last two are lists, of names and of the holes that tell if they apply.
 */
export function template(html, bindings, isElement, isSvg) {
  let content
  return {
    bindings,
    isElement,
    get content() {
      if (!content) {
        const element = document.createElement('template')
        element.innerHTML = isSvg ? `<svg>${html}</svg>` : html
        content = element.content
        if (isSvg) content.replaceChildren(...content.firstChild.childNodes)
      }
      return content
    },
  }
}

export const create = (template, ...holes) => new Markup(template, holes)
export const component = render => new Component(render)
export const list = (items, render) => new List(items, render)
export const title = children => new Title(children)

/** Keeps what is shown until the condition itself changes, and not each time something in it does. */
export function when(condition, then, otherwise) {
  return new Memo(condition).value ? then() : otherwise()
}

let ids = 0
/** The server has given out ids with g on the whole page, so what an island makes later starts with something else. */
let letter = 'g'
export const uniqueId = () => `${letter}${ids++}`

// A region is where a hole's content is: a parent, and what the content is between. Without start and end, it is
// everything in the parent.

const isMark = (node, mark) => node.nodeType === Node.COMMENT_NODE && node.data === mark
const isEmpty = value => value == null || typeof value === 'boolean'

function endOf(start) {
  let depth = 0
  for (let node = start; node; node = node.nextSibling) {
    if (isMark(node, '$')) depth++
    else if (isMark(node, '/') && --depth === 0) return node
  }
  throw new Error('The HTML from the server has been changed on the way.')
}

/** Goes to a node in a template, or to the same node in the server's HTML where the holes are filled. */
function find(first, path) {
  let node = first
  path.forEach((steps, level) => {
    if (level > 0) node = node.firstChild
    for (; steps > 0; steps--) node = (isMark(node, '$') ? endOf(node) : node).nextSibling
  })
  if (!node) throw new Error('The HTML from the server is not what the page expects.')
  return node
}

function resolve(value) {
  while (value instanceof Component) value = untrack(value.render)
  return value
}

/** Fields that the user may have changed before the page was taken over. */
let fields = []

function apply(node, kind, hole, name, holes, hydrating) {
  let first = hydrating
  const attribute = (read, set) =>
    bind(() => {
      const value = read()
      if (!first) set(value)
      first = false
    })

  switch (kind) {
    case 'hole':
      return fill({ parent: node.parentNode, start: node, end: endOf(node) }, holes[hole], hydrating)
    case 'content':
      return fill({ parent: node, start: null, end: null }, holes[hole], hydrating)
    case 'on': {
      const handler = holes[hole]()
      return node.addEventListener(name, event => batch(() => handler(event)))
    }
    case 'spread':
      return spread(node, holes[hole], name, hydrating)
    case 'attribute':
      return attribute(holes[hole], value => value == null ? node.removeAttribute(name) : setAttribute(node, name, value))
    case 'flag':
      return attribute(holes[hole], value => node.toggleAttribute(name, !!value))
    case 'class':
      return attribute(
        () => hole.map((h, i) => h < 0 ? name[i] : name[i] == null ? holes[h]() : holes[h]() ? name[i] : '')
          .filter(Boolean).join(' '),
        value => node.setAttribute('class', value))
    case 'property':
      // The server can't choose in a <select>, so it is done here.
      if (node.localName === 'select') first = false
      else if (hydrating && node.localName !== 'option') fields.push(node)
      return attribute(holes[hole], value => setProperty(node, name, value))
    case 'html':
      return attribute(holes[hole], value => (node.innerHTML = value ?? ''))
  }
}

const addresses = ['href', 'xlink:href', 'src', 'action', 'formaction', 'data']
const javaScriptAddress = /^[\0- ]*j[\t\n\r]*a[\t\n\r]*v[\t\n\r]*a[\t\n\r]*s[\t\n\r]*c[\t\n\r]*r[\t\n\r]*i[\t\n\r]*p[\t\n\r]*t[\t\n\r]*:/i

/** An address that runs as JavaScript gets something before it, so that it leads nowhere. Server.cs does the same. */
function setAttribute(node, name, value) {
  const isCode = addresses.includes(name.toLowerCase()) && javaScriptAddress.test(value)
  node.setAttribute(name, isCode ? `unsafe:${value}` : value)
}

/** Leaves a field alone that already has the value, since the user may be writing something that isn't a number yet. */
function setProperty(node, name, value) {
  value ??= ''
  if (node[name] === value) return
  node[name] = value
  // Safari checks a date before it has emptied it, and then says that the form can't be sent. Once more makes it look again.
  if (value === '') node[name] = value
}

/**
 * Gives an element the attributes and event handlers in an object. The names are as in React.
 * @param own The attributes that the element has itself. They stay as they are.
 */
function spread(node, hole, own, hydrating) {
  let before = {}
  let first = hydrating
  const handlers = {}
  bind(() => {
    const now = hole() ?? {}
    for (const name of new Set([...Object.keys(before), ...Object.keys(now)])) {
      const value = now[name]
      if (name.startsWith('on')) {
        if (!(name in handlers)) node.addEventListener(name.slice(2).toLowerCase(), event => batch(() => handlers[name]?.(event)))
        handlers[name] = value
      } else if (own.includes(attributeName(name).toLowerCase())) continue
      // The server can't choose in a <select>.
      else if (first && (name !== 'value' || node.localName !== 'select')) {
        if (isContent(name)) fields.push(node)
      } else if (value === before[name]) continue
      else if (isContent(name)) setProperty(node, name, value)
      else if (value == null || value === false) node.removeAttribute(attributeName(name))
      else setAttribute(node, attributeName(name), value === true ? '' : value)
    }
    before = now
    first = false
  })
}

/** Whether it is what the user has written or chosen, which only the element itself knows, and not its attributes. */
const isContent = name => name === 'value' || name === 'checked' || name === 'files'

const attributeName = name => name === 'htmlFor' ? 'for' : name

/** Shows what a hole gives, and shows it again when that changes. */
function fill(region, hole, hydrating) {
  let text = null
  let first = true
  bind(() => {
    const value = resolve(hole())
    const claim = first && hydrating
    if (isEmpty(value) || typeof value !== 'object') {
      const data = isEmpty(value) ? '' : String(value)
      if (claim) text = data ? firstIn(region) : null
      else if (text) text.data = data
      else {
        if (!first) clear(region)
        text = data ? region.parent.insertBefore(document.createTextNode(data), region.end) : null
      }
    } else {
      if (!first) clear(region)
      text = null
      show(value, region, claim)
    }
    first = false
  })
}

const firstIn = ({ parent, start }) => start ? start.nextSibling : parent.firstChild

function clear({ parent, start, end }) {
  if (!start) parent.textContent = ''
  else while (start.nextSibling !== end) start.nextSibling.remove()
}

/** Puts a view in an empty region, or takes over what is there. */
function show(value, region, hydrating) {
  if (value instanceof Markup) place(value, region.parent, region.end, hydrating ? firstIn(region) : null)
  else if (value instanceof List) showList(value, region, hydrating)
  else if (value instanceof Title) bind(() => (document.title = textOf(value.children)))
  else throw new Error(`${value?.constructor.name ?? value} can't be shown. Make it a string first.`)
}

/** @param claim The first node from the server, or null to make new ones. */
function place({ template, holes }, parent, before, claim) {
  const content = claim ? null : document.importNode(template.content, true)
  const first = claim ?? content.firstChild
  // All nodes are found before the holes are filled, since that adds nodes.
  const nodes = template.bindings.map(([path]) => find(first, path))
  template.bindings.forEach(([, kind, hole, name], i) => apply(nodes[i], kind, hole, name, holes, !!claim))
  if (content) parent.insertBefore(content, before)
  return first
}

function textOf(value) {
  value = resolve(value)
  if (isEmpty(value)) return ''
  if (!(value instanceof Markup)) return String(value)
  const { template, holes } = value
  let text = ''
  let hole = 0
  for (const node of template.content.childNodes) {
    if (isMark(node, '$')) text += textOf(holes[hole++]())
    else if (node.nodeType === Node.TEXT_NODE) text += node.data
  }
  return text
}

function showList({ items, render }, region, hydrating) {
  let rows = []
  onCleanup(() => rows.forEach(r => r.dispose()))

  const create = (item, before, claim) => {
    const [[first, last], dispose] = root(() => {
      const value = resolve(render(item))
      if (value instanceof Markup && value.template.isElement) {
        const element = place(value, region.parent, before, claim)
        return [element, element]
      }
      const start = claim ?? region.parent.insertBefore(document.createComment('$'), before)
      const end = claim ? endOf(claim) : region.parent.insertBefore(document.createComment('/'), before)
      fill({ parent: region.parent, start, end }, () => value, !!claim)
      return [start, end]
    })
    return { item, first, last, dispose }
  }

  bind(() => {
    const next = [...items()]
    untrack(() => {
      if (hydrating) {
        let claim = firstIn(region)
        rows = next.map(item => {
          const row = create(item, null, claim)
          claim = row.last.nextSibling
          return row
        })
        hydrating = false
      } else rows = update(region, rows, next, create)
    })
  })
}

function update(region, rows, items, create) {
  let start = 0
  let oldEnd = rows.length
  let end = items.length
  const next = new Array(end)
  while (start < oldEnd && start < end && rows[start].item === items[start]) next[start] = rows[start++]
  while (oldEnd > start && end > start && rows[oldEnd - 1].item === items[end - 1]) next[--end] = rows[--oldEnd]

  // The same item can be there more than once, such as a string.
  const old = new Map()
  for (let i = oldEnd - 1; i >= start; i--) {
    const { item } = rows[i]
    const same = old.get(item)
    if (same) same.push(i)
    else old.set(item, [i])
  }
  const from = items.slice(start, end).map(item => old.get(item)?.pop() ?? -1)

  if (from.every(i => i < 0) && start === 0 && oldEnd === rows.length && end === items.length) {
    rows.forEach(r => r.dispose())
    if (rows.length > 0) clear(region)
  } else {
    for (const i of [...old.values()].flat()) {
      const { first, last, dispose } = rows[i]
      dispose()
      while (first !== last && first.nextSibling !== last) first.nextSibling.remove()
      last.parentNode.removeChild(last)
      if (first !== last) first.parentNode.removeChild(first)
    }
  }

  const after = end < items.length ? next[end].first : region.end
  const stay = longestRising(from)
  if (stay.size === 0 && from.every(i => i < 0)) {
    for (let i = start; i < end; i++) next[i] = create(items[i], after, null)
    return next
  }

  const active = document.activeElement
  let before = after
  for (let i = end - 1; i >= start; i--) {
    const index = from[i - start]
    if (index < 0) next[i] = create(items[i], before, null)
    else {
      next[i] = rows[index]
      if (!stay.has(i - start)) move(next[i], region.parent, before)
    }
    before = next[i].first
  }
  // A moved field loses focus.
  if (active !== document.activeElement && active?.isConnected) active.focus()
  return next
}

function move({ first, last }, parent, before) {
  for (let node = first; ;) {
    const following = node.nextSibling
    parent.insertBefore(node, before)
    if (node === last) return
    node = following
  }
}

/** The places of the most rows that can stay where they are, because they already are in order. */
function longestRising(from) {
  const previous = new Array(from.length)
  const ends = []
  from.forEach((value, i) => {
    if (value < 0) return
    let low = 0
    let high = ends.length
    while (low < high) {
      const middle = (low + high) >> 1
      if (from[ends[middle]] < value) low = middle + 1
      else high = middle
    }
    previous[i] = low > 0 ? ends[low - 1] : -1
    ends[low] = i
  })
  const stay = new Set()
  for (let i = ends.length > 0 ? ends[ends.length - 1] : -1; i >= 0; i = previous[i]) stay.add(i)
  return stay
}

/**
 * Takes over the page that the server has rendered.
 * @param render Makes the page of the JSON that came with it.
 */
export function start(render) {
  const region = { parent: document.getElementById('root'), start: null, end: null }
  takeOver(region, () => component(() => render(readJson('pageside-props'))))
  replay()
}

/** Reads what the server wrote last in the page. HTML from a user can have an element with the same id, but it comes before. */
const readJson = id => JSON.parse([...document.querySelectorAll(`script#${id}`)].pop().textContent)

let islands
/** Where the islands are, or null when all of the page is taken over. */
let regions = null

/**
 * Takes over the islands with a component, on a page that only the server has. Each is between <!--island 0--> and <!--/island-->,
 * where the number is its place in the JSON.
 * @param render Makes the component of its part of the JSON.
 */
export function island(name, render) {
  islands ??= findIslands()
  for (const { island, region } of islands.filter(({ island }) => island.name === name)) {
    const before = ids
    ;[ids, letter] = [island.id, 'g']
    try {
      takeOver(region, () => component(() => render(island)))
    } finally {
      ;[ids, letter] = [before, 'i']
    }
  }
  islands = islands.filter(({ island }) => island.name !== name)
  if (islands.length === 0) replay()
}

function findIslands() {
  // If the script of one can't be loaded, the others still get their clicks.
  addEventListener('load', replay)
  const { islands, culture } = readJson('pageside-islands')
  const comments = document.createTreeWalker(document.body, NodeFilter.SHOW_COMMENT)
  const starts = []
  while (comments.nextNode()) {
    const number = /^island (\d+)$/.exec(comments.currentNode.data)
    if (number) starts[number[1]] = comments.currentNode
  }
  regions = starts.map(start => {
    let end = start
    while (!isMark(end, '/island')) end = end.nextSibling
    return { parent: end.parentNode, start, end }
  })
  return islands.map((island, i) => ({ island: { ...island, culture }, region: regions[i] }))
}

/** Outside the islands, a click has already done what it should. */
const isTakenOver = element => regions?.every(({ start, end }) =>
  start.compareDocumentPosition(element) & Node.DOCUMENT_POSITION_PRECEDING
  || end.compareDocumentPosition(element) & Node.DOCUMENT_POSITION_FOLLOWING) !== true

/** @param view Makes a component. Then what the page reads outside its markup doesn't make all of it again. */
function takeOver(region, view) {
  const first = ids
  const before = nodesIn(region).map(node => node.cloneNode(true))
  try {
    batch(() => fill(region, view, true))
  } catch (error) {
    // Something, perhaps a browser extension, has changed the HTML. The page works, but is made again.
    reportError(error)
    fields = []
    clear(region)
    ids = first
    try {
      batch(() => fill(region, view, false))
    } catch (error) {
      // Then it was the page itself. It can still be read.
      clear(region)
      before.forEach(node => region.parent.insertBefore(node, region.end))
      throw error
    }
  }
  // Tells the page what was typed before it was listening.
  for (const field of fields) {
    if (field.value !== field.defaultValue) field.dispatchEvent(new Event('input', { bubbles: true }))
    if (field.checked !== field.defaultChecked) field.dispatchEvent(new Event('change', { bubbles: true }))
  }
  fields = []
}

function nodesIn(region) {
  const nodes = []
  for (let node = firstIn(region); node && node !== region.end; node = node.nextSibling) nodes.push(node)
  return nodes
}

/** Does what the early clicks should have done, and sends the forms. The browser has already followed links and such. */
function replay() {
  const early = globalThis.csjsxEvents
  if (!early) return // A content security policy may stop the script that keeps them.
  removeEventListener('click', early.add, true)
  removeEventListener('submit', early.add, true)
  const onlyHandlers = event => event.preventDefault()
  const events = early.splice(0).filter(e => e.target instanceof Element && e.target.isConnected)
  addEventListener('click', onlyHandlers, true)
  for (const event of events) {
    if (event.type === 'click' && isTakenOver(event.target)) event.target.dispatchEvent(new MouseEvent('click', event))
  }
  removeEventListener('click', onlyHandlers, true)
  // Someone who doesn't want to wait may send the same form more than once.
  const forms = new Map(events.filter(e => e.type === 'submit').map(e => [e.target, e.submitter]))
  forms.forEach((button, form) => { if (form.isConnected) form.requestSubmit(button?.form === form ? button : null) })
}
