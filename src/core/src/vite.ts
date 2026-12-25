import { join, resolve } from 'node:path'
import type { Plugin } from 'vite'
import { renderForDotNet } from './dev-server.ts'

const browser = 'virtual:norrsken/browser'
const server = 'virtual:norrsken/server'

/**
 * Builds the pages twice: split into files for the browser, and as one file for V8 on the server.
 * The dev server doesn't build. It renders each page for .NET from the source files, and updates it in the browser.
 * @param renderer The package that shows the pages. It exports `hydrate` from /browser and `serve` from /server.
 * @param dedupe Packages that must exist only once in the app.
 * @param include What the renderer imports in the browser. The dev server prepares it before the first page.
 */
export function norrsken(renderer: string, dedupe: string[], include: string[] = []): Plugin {
  const dist = resolve('dist')

  // The entries live in the app rather than in a package, so that Vite looks for pages in the app's folder.
  const entries: Record<string, string> = {
    [browser]: `
      import { hydrate } from '${renderer}/browser'
      hydrate(import.meta.glob('/Pages/**/*.tsx'))`,
    [server]: `
      import { serve } from '${renderer}/server'
      export const render = serve(import.meta.glob('/Pages/**/*.tsx', { eager: true }))`,
  }

  return {
    name: 'norrsken',
    config: (_, { command }) => ({
      appType: 'custom',
      base: '/norrsken/',
      resolve: { dedupe },
      builder: {},
      // V8 has nothing to import from, so all of it has to be in the build. The dev server is Node.
      ssr: command === 'build' ? { target: 'webworker', noExternal: true } : {},
      optimizeDeps: { entries: ['Pages/**/*.tsx'], include },
      environments: {
        client: {
          build: { outDir: join(dist, 'client'), manifest: true, emptyOutDir: true, rolldownOptions: { input: browser } },
        },
        ssr: {
          build: {
            outDir: dist,
            emptyOutDir: false,
            copyPublicDir: false,
            rolldownOptions: {
              input: server,
              output: { format: 'iife', entryFileNames: 'server.js', codeSplitting: false },
            },
          },
        },
      },
    }),
    // Returning a function puts it after Vite's own checks of who is asking.
    configureServer: vite => () => renderForDotNet(vite, join(dist, 'dev-server'), '\0' + browser, server),
    resolveId: id => (id in entries ? '\0' + id : undefined),
    load: id => entries[id.slice(1)],
  }
}
