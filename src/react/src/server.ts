import { servePages, type Pages } from '@norrsken/core/server'
import { createElement, type ComponentType } from 'react'
import { renderToString } from 'react-dom/server.browser'

export const serve = (pages: Pages) =>
  servePages<ComponentType<any>>(pages, ({ component, json, lang }) =>
    // React puts <title>, <meta> and <link> from the page in the head. There must be no <head> and nothing
    // beside #root here: siblings would change the ids from useId, and they would not match the browser's.
    renderToString(
      createElement('html', { lang },
        createElement('body', null,
          createElement('div', { id: 'root' },
            createElement(component, JSON.parse(json)))))))
