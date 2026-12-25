import './v8.ts'

export type Pages = Record<string, unknown>

/**
 * Gives .NET a function that renders a page. V8 finds it by its name, and the dev server uses what is returned.
 * @param render Returns a whole document with the page in an element with the id root. .NET adds what the browser
 * needs right after `<head>` and before `</body>`.
 */
export function servePages<Component>(
  pages: Pages,
  render: (page: { component: Component; json: string; lang: string }) => string,
) {
  const renderPage = (name: string, json: string, lang: string) => {
    const page = pages[`/Pages/${name}.tsx`] as { default?: Component } | undefined
    if (!page?.default) throw new Error(`Pages/${name}.tsx is missing or has no default export.`)
    return render({ component: page.default, json, lang })
  }
  Object.assign(globalThis, { __norrskenRender: renderPage })
  return renderPage
}
