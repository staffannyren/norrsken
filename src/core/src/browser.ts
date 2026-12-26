export type Pages = Record<string, () => Promise<unknown>>

/** Loads the page that the server rendered, with its view model as JSON and the element it is in. */
export async function loadPage<Component>(pages: Pages) {
  const data = document.getElementById('norrsken-props')!
  const page = (await pages[`/Pages/${data.dataset.page}.tsx`]()) as { default: Component }
  return { component: page.default, json: data.textContent!, root: document.getElementById('root')! }
}
