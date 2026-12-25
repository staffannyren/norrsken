import { servePages, type Pages } from '@norrsken/core/server'
import type { Component } from 'solid-js'
import { escape, generateHydrationScript, renderToString, ssr } from 'solid-js/web'
import { Page } from './page.ts'

const document = ['<html lang="', '"><head>', '</head><body><div id="root">', '</div></body></html>']

// Solid uses setTimeout to clean up after a page. V8 has no timers, so the cleanup runs as soon as the page is done.
const cleanups: (() => void)[] = []
if (!('setTimeout' in globalThis)) {
  Object.assign(globalThis, {
    setTimeout(run: () => void, delay = 0) {
      if (delay > 0) throw new Error('Timers are not available when a page renders on the server.')
      cleanups.push(run)
    },
  })
}

/** @param read Turns the view model into props. */
export const serve = (pages: Pages, read: (json: string) => any = JSON.parse) =>
  servePages<Component<any>>(pages, ({ component, json, lang }) => {
    try {
      // Solid adds what the page has in <Title>, <Meta> and <Link> before </head>.
      return renderToString(() =>
        ssr(document, escape(lang), generateHydrationScript(), escape(Page(component, read(json)) as any)))
    } finally {
      cleanups.splice(0).forEach(run => run())
    }
  })
