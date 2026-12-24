import { norrsken as core } from '@norrsken/core/vite'
import type { PluginOption } from 'vite'
import solid from 'vite-plugin-solid'

/** Builds the app's Solid pages. Solid's own plugin is included, because it must be set up for hydration. */
export const norrsken = (): PluginOption => [solid({ ssr: true }), core('@norrsken/solid', ['solid-js', '@solidjs/meta'])]
