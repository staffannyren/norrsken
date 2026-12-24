import { loadPage, type Pages } from '@norrsken/core/browser'
import type { Component } from 'solid-js'
import { hydrate as hydrateRoot } from 'solid-js/web'
import { Page } from './page.ts'

/** Lets Solid take over the page that the server rendered. */
export async function hydrate(pages: Pages) {
  const { component, props, root } = await loadPage<Component<any>>(pages)
  hydrateRoot(() => Page(component, props), root)
}
