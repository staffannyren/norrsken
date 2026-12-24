import type { Pages } from '@norrsken/core/server'
import { serve as serveSolid } from '@norrsken/solid/server'

// The page reads the JSON itself, into the same types as in C#.
export const serve = (pages: Pages) => serveSolid(pages, json => ({ json }))
