// Most browsers have Temporal. Only the others download the polyfill, which is larger than everything else together.
export const Temporal = globalThis.Temporal ?? (await import('./polyfill.js')).Temporal
