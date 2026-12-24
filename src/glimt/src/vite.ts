import { norrsken as core } from '@norrsken/core/vite'
import { resolve } from 'node:path'
import type { PluginOption } from 'vite'
import solid from 'vite-plugin-solid'
import { output } from './output.ts'

/** Builds the pages that the glimt command has translated from C#. */
export const norrsken = (): PluginOption => [
  solid({ ssr: true }),
  core('@norrsken/glimt', ['solid-js', '@solidjs/meta', 'metano-runtime'], resolve(output)),
]
