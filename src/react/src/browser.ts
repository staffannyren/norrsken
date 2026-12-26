import { loadPage, type Pages } from '@norrsken/core/browser'
import { createElement, type ComponentType } from 'react'
import { hydrateRoot } from 'react-dom/client'

/** Lets React take over the page that the server rendered. */
export async function hydrate(pages: Pages) {
  const { component, json, root } = await loadPage<ComponentType<any>>(pages)
  hydrateRoot(root, createElement(component, JSON.parse(json)))
}
