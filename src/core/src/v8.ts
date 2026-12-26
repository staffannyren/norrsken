// V8 has the JavaScript language but not the web APIs. These are the ones that React and Solid need to load and to log.
// Import this file before them.

declare const __norrskenLog: (level: string, message: string) => void

const log = (level: string) => (...args: unknown[]) =>
  __norrskenLog(level, args.map(a => (a instanceof Error ? (a.stack ?? a.message) : String(a))).join(' '))

const missing: Record<string, unknown> = {
  console: { log: log('info'), info: log('info'), debug: log('info'), warn: log('warn'), error: log('error') },

  TextEncoder: class {
    encode(text = '') {
      const bytes = encodeURIComponent(text.toWellFormed()).replace(/%(..)/g, (_, hex) => String.fromCharCode(parseInt(hex, 16)))
      return Uint8Array.from(bytes, c => c.charCodeAt(0))
    }
  },

  // React only sends messages when it streams, which Norrsken doesn't do.
  MessageChannel: class {
    port1 = {}
    port2 = { postMessage() { throw new Error('MessageChannel is not available when a page renders on the server.') } }
  },
}

for (const [name, value] of Object.entries(missing)) {
  if (!(name in globalThis)) Object.assign(globalThis, { [name]: value })
}

export {}
