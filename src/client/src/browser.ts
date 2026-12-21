import { createElement, type ComponentType } from 'react'
import { hydrateRoot } from 'react-dom/client'

type Pages = Record<string, () => Promise<unknown>>

/** Lets React take over the page that the server rendered. */
export async function hydrate(pages: Pages) {
  const data = document.getElementById('norrsken-props')!
  const page = (await pages[`/Pages/${data.dataset.page}.tsx`]()) as { default: ComponentType<any> }
  hydrateRoot(document.getElementById('root')!, createElement(page.default, JSON.parse(data.textContent!)))
}
