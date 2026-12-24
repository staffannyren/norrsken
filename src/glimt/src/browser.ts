import type { Pages } from '@norrsken/core/browser'
import { hydrate as hydrateSolid } from '@norrsken/solid/browser'

// The page reads the JSON itself, into the same types as in C#.
export const hydrate = (pages: Pages) => hydrateSolid(pages, json => ({ json }))
