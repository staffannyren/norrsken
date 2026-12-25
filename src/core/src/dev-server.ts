import { mkdirSync, rmSync, writeFileSync } from 'node:fs'
import type { IncomingMessage, ServerResponse } from 'node:http'
import type { AddressInfo } from 'node:net'
import { dirname } from 'node:path'
import { json } from 'node:stream/consumers'
import type { EnvironmentModuleNode, ViteDevServer } from 'vite'

const path = '/@norrsken/render'

type Render = (page: string, props: string, language: string) => string

/**
 * Renders pages for .NET while Vite's dev server is running.
 * @param file Where to tell .NET that the server is running. The file is there for as long as the server is.
 * @param browser The module that starts the page in the browser.
 * @param server The module that gives the render function.
 */
export function renderForDotNet(vite: ViteDevServer, file: string, browser: string, server: string) {
  const { base, server: options, logger } = vite.config
  const http = vite.httpServer!
  http.once('listening', () => {
    const host = typeof options.host === 'string' && !['0.0.0.0', '::'].includes(options.host) ? options.host : 'localhost'
    // Images and fonts in CSS would otherwise be looked for in the app.
    options.origin ??= `${options.https ? 'https' : 'http'}://${host}:${(http.address() as AddressInfo).port}`
    mkdirSync(dirname(file), { recursive: true })
    writeFileSync(file, `${options.origin}${base}${path.slice(1)}`)
  })
  vite.printUrls = () => logger.info('  Pages are updated when you save them. Open the address of the .NET app.')

  const remove = () => rmSync(file, { force: true })
  http.once('close', remove)
  process.once('exit', remove)
  for (const signal of ['SIGINT', 'SIGHUP']) process.once(signal, () => process.exit())

  vite.middlewares.use(path, async (request: IncomingMessage, response: ServerResponse, next: (error: unknown) => void) => {
    try {
      const { page, props, language } = (await json(request)) as { page: string; props: string; language: string }
      const answer = await render(vite, page, props, language, browser, server)
      response.setHeader('Content-Type', 'application/json').end(JSON.stringify(answer))
    } catch (error) {
      next(error)
    }
  })
}

async function render(vite: ViteDevServer, page: string, props: string, language: string, browser: string, server: string) {
  try {
    const { render } = (await vite.ssrLoadModule(server)) as { render: Render }
    const html = render(page, props, language)
    return { html, head: (await styles(vite, page)) + (await scripts(vite, browser)) }
  } catch (thrown) {
    const error = thrown instanceof Error ? thrown : new Error(String(thrown))
    vite.ssrFixStacktrace(error)
    // The browser shows the error, and looks again when something is saved.
    vite.watcher.once('all', () => vite.environments.client.hot.send({ type: 'full-reload' }))
    return { head: await scripts(vite), error: error.stack ?? error.message }
  }
}

/** The script that starts the page, if there is one, and what Vite and its plugins need before it. */
async function scripts(vite: ViteDevServer, start?: string) {
  const { base, server } = vite.config
  const script = start ? `<script type="module" src="/@id/${start.replace('\0', '__x00__')}"></script>` : ''
  const html = await vite.transformIndexHtml('/', `<head>${script}</head>`)
  // The document comes from the app, so what is in it has to say that the files are here.
  return html.replace(/^[\s\S]*<head>|<\/head>[\s\S]*$/g, '').replaceAll(`"${base}`, `"${server.origin}${base}`)
}

/** The page's CSS, so that it looks right from the start. Vite's script takes over these elements. */
async function styles(vite: ViteDevServer, page: string) {
  const { ssr, client } = vite.environments
  const files = new Set<string>()
  const seen = new Set<EnvironmentModuleNode>()
  const collect = (module?: EnvironmentModuleNode) => {
    if (!module || seen.has(module)) return
    seen.add(module)
    if (module.id && /\.(css|less|sass|scss|styl|stylus|pcss|postcss)$/.test(module.id)) files.add(module.id)
    module.importedModules.forEach(collect)
  }
  collect(await ssr.moduleGraph.getModuleByUrl(`/Pages/${page}.tsx`))

  let html = ''
  for (const id of files) {
    const css = await client.transformRequest(`${ssr.moduleGraph.getModuleById(id)!.url}?direct`)
    html += `<style data-vite-dev-id="${id}">${css?.code.replaceAll('</', '<\\/') ?? ''}</style>`
  }
  return html
}
