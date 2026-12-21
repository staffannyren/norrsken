import './v8.ts'
import { createElement, type ComponentType } from 'react'
import { renderToString } from 'react-dom/server.browser'

/** Gives .NET a function that renders a page to a whole document. */
export function serve(pages: Record<string, unknown>) {
  Object.assign(globalThis, {
    __norrskenRender(name: string, props: string, lang: string) {
      const page = pages[`/Pages/${name}.tsx`] as { default?: ComponentType<any> } | undefined
      if (!page?.default) throw new Error(`Pages/${name}.tsx is missing or has no default export.`)

      // React puts <title>, <meta> and <link> from the page in the head. There must be no <head> and nothing
      // beside #root here: siblings would change the ids from useId, and they would not match the browser's.
      return renderToString(
        createElement('html', { lang },
          createElement('body', null,
            createElement('div', { id: 'root' },
              createElement(page.default, JSON.parse(props))))))
    },
  })
}
