import { join, resolve } from 'node:path'
import type { Plugin } from 'vite'

const browser = 'virtual:norrsken/browser'
const server = 'virtual:norrsken/server'

/**
 * Builds the pages twice: split into files for the browser, and as one file for V8 on the server.
 * @param renderer The package that shows the pages. It exports `hydrate` from /browser and `serve` from /server.
 * @param dedupe Packages that must exist only once in the app.
 * @param root The folder that has the Pages folder. The app's own folder when left out.
 */
export function norrsken(renderer: string, dedupe: string[], root?: string): Plugin {
  const dist = resolve('dist')

  // The entries live in the app rather than in a package, so that Vite looks for pages in the app's folder.
  const entries: Record<string, string> = {
    [browser]: `
      import { hydrate } from '${renderer}/browser'
      hydrate(import.meta.glob('/Pages/**/*.tsx'))`,
    [server]: `
      import { serve } from '${renderer}/server'
      serve(import.meta.glob('/Pages/**/*.tsx', { eager: true }))`,
  }

  return {
    name: 'norrsken',
    config: () => ({
      root,
      base: '/norrsken/',
      resolve: { dedupe },
      builder: {},
      ssr: { target: 'webworker', noExternal: true },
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
    resolveId: id => (id in entries ? '\0' + id : undefined),
    load: id => entries[id.slice(1)],
  }
}
