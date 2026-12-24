const templates = new Map()
const views = new Map() // id → { first, last, end }
const holes = new Map() // id → element, or the comment that starts the hole
let dispatch

export const connect = f => { dispatch = f }

export function define(id, html, count) {
  const template = document.createElement('template')
  template.innerHTML = html
  // The outermost nodes must stay the same while holes between them change.
  template.content.prepend(document.createComment(''))
  template.content.append(document.createComment(''))
  templates.set(id, { content: template.content, count })
}

export function create(template, id) {
  const { content, count } = templates.get(template)
  const copy = content.cloneNode(true)
  const comments = document.createTreeWalker(copy, NodeFilter.SHOW_COMMENT)
  while (comments.nextNode()) {
    const { data } = comments.currentNode
    if (data !== '' && data !== '/') holes.set(id + 1 + Number(data), comments.currentNode)
  }
  for (let i = 0; i < count; i++) {
    const element = copy.querySelector(`[data-h${i}]`)
    if (!element) continue
    element.removeAttribute(`data-h${i}`)
    holes.set(id + 1 + i, element)
  }
  views.set(id, { first: copy.firstChild, last: copy.lastChild, end: id + count })
}

const endOf = hole => {
  let node = hole.nextSibling
  for (let depth = 0; ; node = node.nextSibling) {
    if (node.nodeType !== Node.COMMENT_NODE || node.data === '') continue
    if (node.data !== '/') depth++
    else if (depth-- === 0) return node
  }
}

export function text(id, value) {
  const start = holes.get(id)
  const node = start.nextSibling
  if (node.nodeType === Node.TEXT_NODE && node.nextSibling.data === '/') {
    node.data = value
    return
  }
  const end = endOf(start)
  while (start.nextSibling !== end) start.nextSibling.remove()
  if (value) start.after(value)
}

export function attribute(id, name, value) {
  const element = holes.get(id)
  if (name === 'value') element.value = value ?? ''
  else if (value === null) element.removeAttribute(name)
  else element.setAttribute(name, value)
}

export const listen = (id, name) =>
  holes.get(id).addEventListener(name, e => dispatch(id, String(e.target.value ?? '')))

const nodesOf = ({ first, last }) => {
  const nodes = [first]
  while (nodes.at(-1) !== last) nodes.push(nodes.at(-1).nextSibling)
  return nodes
}

export function insert(hole, id, before) {
  const next = before ? views.get(before).first : endOf(holes.get(hole))
  next.before(...nodesOf(views.get(id)))
}

export function remove(id) {
  const view = views.get(id)
  nodesOf(view).forEach(n => n.remove())
  views.delete(id)
  for (let hole = id + 1; hole <= view.end; hole++) holes.delete(hole)
}

export const appendTo = (selector, id) => document.querySelector(selector).replaceChildren(...nodesOf(views.get(id)))
