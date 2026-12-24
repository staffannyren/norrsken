import { loadPage, type Pages } from '@norrsken/core/browser'
import type { Component } from 'solid-js'
import { hydrate as hydrateRoot } from 'solid-js/web'
import { Page } from './page.ts'

/**
 * Lets Solid take over the page that the server rendered.
 * @param read Turns the view model into props.
 */
export async function hydrate(pages: Pages, read: (json: string) => any = JSON.parse) {
  const { component, json, root } = await loadPage<Component<any>>(pages)
  const props = read(json)
  hydrateRoot(() => Page(component, props), root)
}
