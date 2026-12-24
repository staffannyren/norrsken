import { execFileSync } from 'node:child_process'
import { globSync, readFileSync, renameSync } from 'node:fs'

const run = (...args: string[]) => execFileSync('dotnet', args, { cwd: '..', stdio: 'inherit' })

// The build also reports C# errors at the right line in the .csjsx file.
run('build', '--nologo', '-v', 'quiet')
// C# that has no TypeScript counterpart is a warning in Metano. Here it stops the build.
run('tool', 'run', 'metano-typescript', '--', '-p', 'Demo.csproj', '-o', 'web/src/gen', '--clean', '--no-cache', '--skip-package-json', '--warn-as-error')

// Metano always writes .ts, but files with markup must be called .tsx.
for (const file of globSync('src/gen/**/*.ts')) {
  if (/<\/|\/>/.test(readFileSync(file, 'utf8'))) renameSync(file, file + 'x')
}
