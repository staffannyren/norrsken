import type { Plugin } from 'vite'

const browser = 'virtual:norrsken/browser'
const server = 'virtual:norrsken/server'

// The entries live in the app rather than in this package, so that Vite looks for pages in the app's folder.
const entries: Record<string, string> = {
  [browser]: `
    import { hydrate } from '@norrsken/react/browser'
    hydrate(import.meta.glob('/Pages/**/*.tsx'))`,
  [server]: `
    import { serve } from '@norrsken/react/server'
    serve(import.meta.glob('/Pages/**/*.tsx', { eager: true }))`,
}

/** Builds the pages twice: split into files for the browser, and as one file for V8 on the server. */
export function norrsken(): Plugin {
  return {
    name: 'norrsken',
    config: () => ({
      base: '/norrsken/',
      resolve: { dedupe: ['react', 'react-dom'] },
      builder: {},
      ssr: { target: 'webworker', noExternal: true },
      environments: {
        client: {
          build: { outDir: 'dist/client', manifest: true, rolldownOptions: { input: browser } },
        },
        ssr: {
          build: {
            outDir: 'dist',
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
