#!/usr/bin/env node
import { execFileSync } from 'node:child_process'
import { existsSync, globSync, mkdirSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs'
import { dirname, posix } from 'node:path'
import { output } from './output.ts'

// Translates the C# in the current folder to TypeScript, for Vite to build.

const [project, ...others] = globSync('*.csproj')
if (!project || others.length > 0) {
  console.error('Run glimt in a folder with one .csproj file.')
  process.exit(1)
}

function dotnet(...args: string[]) {
  try {
    execFileSync('dotnet', args, { stdio: 'inherit' })
  } catch {
    process.exit(1) // dotnet has already said what is wrong.
  }
}

// The compiler finds the errors in the C#, and points at the right line in the .csjsx file.
dotnet('build', project, '--nologo', '-v', 'quiet', '-clp:NoSummary')

rmSync(output, { recursive: true, force: true })
dotnet(
  'tool', 'run', 'metano-typescript', '--', '-p', project, '-o', `${output}/src`, '--no-cache', '--skip-package-json',
  // C# that has no counterpart in TypeScript is a warning in Metano, and would fail in the browser.
  '--warn-as-error')

// Metano always writes .ts, but a file with markup must be called .tsx.
for (const file of globSync(`${output}/src/**/*.ts`)) {
  if (/<\/|\/>/.test(readFileSync(file, 'utf8'))) renameSync(file, file + 'x')
}

// One module per page, where Vite looks for pages. The generator in Norrsken.Glimt has written what it imports.
for (const file of globSync('Pages/**/*.csjsx')) {
  const page = file.replaceAll('\\', '/').replace(/\.csjsx$/, '')
  const id = page.replace(/[^\p{L}\p{Nd}]/gu, '_')
  const entry = `${output}/src/norrsken/glimt/pages/${id.toLowerCase()}.ts`
  if (!existsSync(entry)) continue // A component that pages use.

  const target = `${output}/${page}.tsx`
  const from = (path: string) => JSON.stringify(posix.relative(posix.dirname(target), path))
  mkdirSync(dirname(target), { recursive: true })
  writeFileSync(target, [
    ...(existsSync(`${page}.css`) ? [`import ${from(`${page}.css`)}`] : []),
    `import { ${id} } from ${from(entry)}`,
    `export default (props: { json: string }) => ${id}.render(props.json)`,
    '',
  ].join('\n'))
}
