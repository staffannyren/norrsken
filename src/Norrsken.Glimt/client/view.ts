// Makes the page's elements, or takes over the ones that the server has sent. Server.cs writes the same HTML.
//
// A hole that shares its element with something else is between the comments <!--$--> and <!--/-->. So is a row in a list,
// unless it is one element. Both sides go through a page in the same order, so that UniqueId gives the same ids.

import { batch, bind, Memo, onCleanup, root, untrack } from './reactive.ts'

export type View = Markup | Component | List | Title | null
type Hole = () => unknown

/**
 * What to do with a hole: the way to its node, the kind, which hole and the name of the attribute or event. For a class
 * attribute the last two are lists, of names and of the holes that tell if they apply.
 */
type Binding = [path: number[], kind: string, hole: any, name: any]

interface Template {
  content: DocumentFragment
  bindings: Binding[]
  isElement: boolean
}

class Markup {
  constructor(readonly template: Template, readonly holes: Hole[]) {}
}

class Component {
  constructor(readonly render: () => View) {}
}

class List {
  constructor(readonly items: () => Iterable<unknown>, readonly render: (item: any) => View) {}
}

class Title {
  constructor(readonly children: View) {}
}

const templates = new Map<string, Template>()

/** @param source What the generator has written: how the holes are used, a new line, and the HTML. */
export function create(source: string, ...holes: Hole[]): View {
  let template = templates.get(source)
  if (!template) {
    const split = source.indexOf('\n')
    const { b: bindings, e: isElement, s: isSvg } = JSON.parse(source.slice(0, split))
    const element = document.createElement('template')
    const html = source.slice(split + 1)
    element.innerHTML = isSvg ? `<svg>${html}</svg>` : html
    const content = element.content
    if (isSvg) content.replaceChildren(...content.firstChild!.childNodes)
    template = { content, bindings, isElement: !!isElement }
    templates.set(source, template)
  }
  return new Markup(template, holes)
}

export const component = (render: () => View): View => new Component(render)
export const list = <T>(items: () => Iterable<T>, render: (item: T) => View): View => new List(items, render)
export const title = (children: View): View => new Title(children)

/** Keeps what is shown until the condition itself changes, and not each time something in it does. */
export function when(condition: () => boolean, then: Hole, otherwise: Hole) {
  return new Memo(condition).value ? then() : otherwise()
}

let ids = 0
export const uniqueId = () => `g${ids++}`

/** Where a hole's content is. Without start and end, it is everything in the parent. */
interface Region {
  parent: Node
  start: Node | null
  end: Node | null
}

const isMark = (node: Node, mark: string) => node.nodeType === Node.COMMENT_NODE && (node as Comment).data === mark
const isEmpty = (value: unknown) => value == null || typeof value === 'boolean'

function endOf(start: Node) {
  let depth = 0
  for (let node: Node | null = start; node; node = node.nextSibling) {
    if (isMark(node, '$')) depth++
    else if (isMark(node, '/') && --depth === 0) return node
  }
  throw new Error('The HTML from the server has been changed on the way.')
}

/** Goes to a node in a template, or to the same node in the server's HTML where the holes are filled. */
function find(first: Node | null, path: number[]) {
  let node = first
  path.forEach((steps, level) => {
    if (level > 0) node = node!.firstChild
    for (; steps > 0; steps--) node = (isMark(node!, '$') ? endOf(node!) : node!).nextSibling
  })
  if (!node) throw new Error('The HTML from the server is not what the page expects.')
  return node
}

function resolve(value: unknown) {
  while (value instanceof Component) value = untrack(value.render)
  return value
}

/** Fields that the user may have changed before the page was taken over. */
let fields: HTMLInputElement[] = []

function apply(node: any, kind: string, hole: any, name: any, holes: Hole[], hydrating: boolean) {
  let first = hydrating
  const attribute = (read: () => unknown, set: (value: any) => void) =>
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
      const handler = holes[hole]() as (event: Event) => void
      return node.addEventListener(name, (event: Event) => batch(() => handler(event)))
    }
    case 'attribute':
      return attribute(holes[hole], value => value == null ? node.removeAttribute(name) : node.setAttribute(name, value))
    case 'flag':
      return attribute(holes[hole], value => node.toggleAttribute(name, !!value))
    case 'class':
      return attribute(
        () => hole.map((h: number, i: number) => h < 0 ? name[i] : name[i] == null ? holes[h]() : holes[h]() ? name[i] : '')
          .filter(Boolean).join(' '),
        value => node.setAttribute('class', value))
    case 'property':
      // The server can't choose in a <select>, so it is done here.
      if (node.localName === 'select') first = false
      else if (hydrating && node.localName !== 'option') fields.push(node)
      return attribute(holes[hole], value => (node[name] = value ?? ''))
    case 'html':
      return attribute(holes[hole], value => (node.innerHTML = value ?? ''))
  }
}

/** Shows what a hole gives, and shows it again when that changes. */
function fill(region: Region, hole: Hole, hydrating: boolean) {
  let text: Text | null = null
  let first = true
  bind(() => {
    const value = resolve(hole())
    const claim = first && hydrating
    if (isEmpty(value) || typeof value !== 'object') {
      const data = isEmpty(value) ? '' : String(value)
      if (claim) text = data ? firstIn(region) as Text : null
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

const firstIn = ({ parent, start }: Region) => start ? start.nextSibling : parent.firstChild

function clear({ parent, start, end }: Region) {
  if (!start) parent.textContent = ''
  else while (start.nextSibling !== end) start.nextSibling!.remove()
}

/** Puts a view in an empty region, or takes over what is there. */
function show(value: unknown, region: Region, hydrating: boolean) {
  if (value instanceof Markup) place(value, region.parent, region.end, hydrating ? firstIn(region) : null)
  else if (value instanceof List) showList(value, region, hydrating)
  else if (value instanceof Title) bind(() => (document.title = textOf(value.children)))
  else throw new Error(`${value?.constructor.name ?? value} can't be shown. Make it a string first.`)
}

/** @param claim The first node from the server, or null to make new ones. */
function place({ template, holes }: Markup, parent: Node, before: Node | null, claim: Node | null) {
  const content = claim ? null : document.importNode(template.content, true)
  const first = claim ?? content!.firstChild!
  // All nodes are found before the holes are filled, since that adds nodes.
  const nodes = template.bindings.map(([path]) => find(first, path))
  template.bindings.forEach(([, kind, hole, name], i) => apply(nodes[i], kind, hole, name, holes, !!claim))
  if (content) parent.insertBefore(content, before)
  return first
}

function textOf(value: unknown): string {
  value = resolve(value)
  if (isEmpty(value)) return ''
  if (!(value instanceof Markup)) return String(value)
  const { template, holes } = value
  let text = ''
  let hole = 0
  for (const node of template.content.childNodes) {
    if (isMark(node, '$')) text += textOf(holes[hole++]())
    else if (node.nodeType === Node.TEXT_NODE) text += (node as Text).data
  }
  return text
}

interface Row {
  item: unknown
  first: Node
  last: Node
  dispose: () => void
}

function showList({ items, render }: List, region: Region, hydrating: boolean) {
  let rows: Row[] = []
  onCleanup(() => rows.forEach(r => r.dispose()))

  const create = (item: unknown, before: Node | null, claim: Node | null): Row => {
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

function update(
  region: Region, rows: Row[], items: unknown[], create: (item: unknown, before: Node | null, claim: null) => Row,
) {
  let start = 0
  let oldEnd = rows.length
  let end = items.length
  const next = new Array<Row>(end)
  while (start < oldEnd && start < end && rows[start].item === items[start]) next[start] = rows[start++]
  while (oldEnd > start && end > start && rows[oldEnd - 1].item === items[end - 1]) next[--end] = rows[--oldEnd]

  // The same item can be there more than once, such as a string.
  const old = new Map<unknown, number[]>()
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
      while (first !== last && first.nextSibling !== last) first.nextSibling!.remove()
      last.parentNode!.removeChild(last)
      if (first !== last) first.parentNode!.removeChild(first)
    }
  }

  const after = end < items.length ? next[end].first : region.end
  const stay = longestRising(from)
  if (stay.size === 0 && from.every(i => i < 0)) {
    for (let i = start; i < end; i++) next[i] = create(items[i], after, null)
    return next
  }

  const active = document.activeElement
  let before: Node | null = after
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
  if (active !== document.activeElement && active?.isConnected) (active as HTMLElement).focus()
  return next
}

function move({ first, last }: Row, parent: Node, before: Node | null) {
  for (let node = first; ; ) {
    const following = node.nextSibling
    parent.insertBefore(node, before)
    if (node === last) return
    node = following!
  }
}

/** The places of the most rows that can stay where they are, because they already are in order. */
function longestRising(from: number[]) {
  const previous = new Array<number>(from.length)
  const ends: number[] = []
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
  const stay = new Set<number>()
  for (let i = ends.length > 0 ? ends[ends.length - 1] : -1; i >= 0; i = previous[i]) stay.add(i)
  return stay
}

/** Takes over the page that the server has rendered. */
export function start(render: (json: string) => View) {
  const element = document.getElementById('root')!
  const page = () => render(document.getElementById('norrsken-props')!.textContent!)
  const region = { parent: element, start: null, end: null }
  try {
    batch(() => fill(region, page, true))
  } catch (error) {
    // Something, perhaps a browser extension, has changed the HTML. The page works, but is made again.
    console.error(error)
    fields = []
    element.textContent = ''
    ids = 0
    batch(() => fill(region, page, false))
  }
  // Tells the page what was typed before it was listening.
  for (const field of fields) {
    if (field.value !== field.defaultValue) field.dispatchEvent(new Event('input', { bubbles: true }))
    if (field.checked !== field.defaultChecked) field.dispatchEvent(new Event('change', { bubbles: true }))
  }
  fields = []
  replayClicks()
}

/** Does what the early clicks should have done. The browser has already followed links and such. */
function replayClicks() {
  const clicks = (globalThis as any).glimtClicks as (MouseEvent[] & { add: (e: Event) => void }) | undefined
  if (!clicks) return // A content security policy may stop the script that keeps them.
  removeEventListener('click', clicks.add, true)
  const onlyHandlers = (event: Event) => event.preventDefault()
  addEventListener('click', onlyHandlers, true)
  for (const click of clicks.splice(0)) {
    if (click.target instanceof Element && click.target.isConnected) click.target.dispatchEvent(new MouseEvent('click', click))
  }
  removeEventListener('click', onlyHandlers, true)
}
