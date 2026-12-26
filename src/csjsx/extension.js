// Suggestions, errors and names in .csjsx files, and names that C# files have in common with them. Norrsken.Glimt.Editor has the
// answers, and runs inside the server that the C# extension has started. The C# extension lets others send questions to it.
const vscode = require('vscode')

const csharpId = 'ms-dotnettools.csharp'
const handler = 'Norrsken.Glimt.Editor.EditorHandler'
const files = { language: 'csjsx', scheme: 'file' }
const codeFiles = { language: 'csharp', scheme: 'file' }

exports.activate = context => {
  const log = vscode.window.createOutputChannel('C# JSX', { log: true })
  const problems = vscode.languages.createDiagnosticCollection('csjsx')
  const status = vscode.languages.createLanguageStatusItem('csjsx', files)
  status.name = 'C# JSX'
  context.subscriptions.push(log, problems, status)

  const server = createServer(context, log)
  const ask = (kind, document, position, more, token) => {
    const open = vscode.workspace.textDocuments.filter(d => vscode.languages.match(files, d)).map(d => [d.uri.fsPath, d.getText()])
    return server.ask(
      { kind, path: document.uri.fsPath, open: Object.fromEntries(open), line: position?.line, character: position?.character, ...more },
      token)
  }

  context.subscriptions.push(
    ...checkProblems(ask, server, problems, status, log),
    ...suggest(ask),
    shareNames(ask, server),
    vscode.languages.registerHoverProvider(files, {
      async provideHover(document, position, token) {
        const { answer } = await ask('hover', document, position, {}, token)
        return answer && new vscode.Hover([new vscode.MarkdownString().appendCodeblock(answer.code ?? '', 'csharp'), answer.text].filter(t => t))
      },
    }),
    vscode.languages.registerDefinitionProvider(files, {
      provideDefinition: async (document, position, token) => (await ask('definition', document, position, {}, token)).answer?.map(location),
    }),
    vscode.languages.registerReferenceProvider(files, {
      provideReferences: async (document, position, _, token) => (await ask('references', document, position, {}, token)).answer?.map(location),
    }),
    vscode.languages.registerRenameProvider(files, {
      async prepareRename(document, position, token) {
        const { answer } = await ask('name', document, position, {}, token)
        if (!answer) throw new Error("This can't be renamed.")
        return range(answer)
      },
      provideRenameEdits: rename(ask),
    }))
}

const range = ({ start, end }) => new vscode.Range(start.line, start.character, end.line, end.character)
const location = ({ path, span }) => new vscode.Location(vscode.Uri.file(path), range(span))

const rename = ask => async (document, position, name, token) => {
  const { answer } = await ask('rename', document, position, { name }, token)
  const change = new vscode.WorkspaceEdit()
  for (const { path, span, text } of answer ?? []) change.replace(vscode.Uri.file(path), range(span), text)
  return change
}

/**
 * Lets names in C# files be found and changed in .csjsx files too. The C# extension only knows the C# that they are turned into.
 */
function shareNames(ask, server) {
  const isGenerated = uri => uri.scheme === 'roslyn-source-generated' && uri.query.includes('Norrsken.Glimt.Generator')
  const find = async (kind, document, position, token) => {
    const [found, { answer }] = await Promise.all([
      server.send(`textDocument/${kind}`, {
        textDocument: { uri: document.uri.toString() },
        position: { line: position.line, character: position.character },
        context: { includeDeclaration: true },
      }, token),
      ask(kind, document, position, {}, token).catch(() => ({})),
    ])
    const places = [found ?? []].flat().map(({ uri, range: span }) => new vscode.Location(vscode.Uri.parse(uri, true), range(span)))
    return answer
      ? [...places.filter(p => !isGenerated(p.uri)), ...answer.filter(p => p.path.endsWith('.csjsx')).map(location)]
      : places
  }

  // VS Code shows what all providers find, unless one of them is exclusive. This one asks the C# server itself.
  const alone = { ...codeFiles, exclusive: true }
  let providers
  const register = () => {
    providers?.dispose()
    providers = vscode.Disposable.from(
      vscode.languages.registerDefinitionProvider(alone, {
        provideDefinition: (document, position, token) => find('definition', document, position, token),
      }),
      vscode.languages.registerReferenceProvider(alone, {
        provideReferences: (document, position, _, token) => find('references', document, position, token),
      }),
      // VS Code asks the last one first. The C# extension gets the names that no .csjsx file has.
      vscode.languages.registerRenameProvider(codeFiles, {
        async prepareRename(document, position, token) {
          const { answer } = await ask('name', document, position, {}, token).catch(() => ({}))
          return answer && range(answer)
        },
        provideRenameEdits: rename(ask),
      }))
  }

  server.onStart(register)
  return { dispose: () => providers?.dispose() }
}

/** The server that the C# extension has started. */
function createServer(context, log) {
  const extension = context.asAbsolutePath('server/Norrsken.Glimt.Editor.dll')
  const started = new vscode.EventEmitter()
  let ready

  // Without a token, vscode-languageclient takes undefined for one more parameter.
  const send = async (method, params, token = new vscode.CancellationTokenSource().token) => {
    const csharp = vscode.extensions.getExtension(csharpId)
    if (!csharp) throw new Error('Needs the C# extension.')
    const { experimental } = await csharp.activate()
    if (!experimental?.sendServerRequest) throw new Error(`Needs a later version of the C# extension than ${csharp.packageJSON.version}.`)
    // Both the name of a request and what vscode-languageclient calls a type, since both are used there.
    const type = Object.assign(new String(method), { method, numberOfParams: 1 })
    return experimental.sendServerRequest(type, params, token)
  }

  // The server loads Norrsken.Glimt.Editor once, and has to do it again if it is started again.
  const start = async () => {
    let answer
    try {
      answer = await send('server/_vs_activateExtension', { assemblyFilePath: extension })
    } catch (error) {
      if (!/already registered/.test(error.message)) throw error
    }

    if (answer && !answer.workspaceMessageHandlers?.includes(handler)) {
      log.warn(JSON.stringify(answer))
      throw new Error('Needs a later version of the C# extension.')
    }

    if (answer) log.info('Norrsken.Glimt.Editor runs in the C# server.')
    started.fire()
  }

  /** Waits until the server can answer. */
  const connect = async () => {
    const current = ready ??= start()
    try {
      await current
    } catch (error) {
      if (ready === current) ready = undefined
      throw error
    }
  }

  const askOnce = async (question, token) => {
    const { response, extensionException } = await send(
      'workspace/_vs_dispatchExtensionMessage', { messageName: handler, message: JSON.stringify(question) }, token)
    if (extensionException) throw new Error(extensionException.Message ?? JSON.stringify(extensionException))
    return typeof response === 'string' ? JSON.parse(response) : response
  }

  return {
    send,
    connect,
    onStart: started.event,

    /** Gives { isLoaded, answer }. It isn't loaded when the server doesn't have the project with the file, which it may get. */
    async ask(question, token) {
      await connect()
      const current = ready
      try {
        return await askOnce(question, token)
      } catch (error) {
        if (token?.isCancellationRequested) return {}
        log.warn(`${question.kind}: ${error.message}`)
        // It may be another server than the last time.
        if (ready === current) ready = undefined
        await connect()
        return askOnce(question, token)
      }
    },

    /** Calls back when the server has started or has loaded the projects. */
    async onChange(callback) {
      const { experimental } = await vscode.extensions.getExtension(csharpId)?.activate() ?? {}
      const listener = experimental?.languageServerEvents?.onServerStateChange?.(() => {
        ready = undefined
        callback()
      })
      if (listener) context.subscriptions.push(listener)
    },
  }
}

/** Shows what is wrong in the files that are open, and in the status whether it can be known. */
function checkProblems(ask, server, problems, status, log) {
  const severity = vscode.LanguageStatusSeverity
  let timer
  let isChecking = false
  let isChanged = false
  let waits = 0

  const say = (text, detail, level = severity.Information, busy = false) => Object.assign(status, { text, detail, severity: level, busy })

  const checkAll = async () => {
    if (isChecking) return void (isChanged = true)
    isChecking = true
    isChanged = false
    let next = 0
    try {
      await server.connect()
      const active = vscode.window.activeTextEditor?.document
      const open = vscode.workspace.textDocuments.filter(d => vscode.languages.match(files, d))
      say('C# JSX')
      for (const document of open.sort((a, b) => (b === active) - (a === active))) {
        const version = document.version
        const { isLoaded, answer } = await ask('problems', document)
        if (!isLoaded) {
          next = 3000
        } else if (document.version === version && !document.isClosed) {
          problems.set(document.uri, answer.map(problem))
        }
      }

      // It can take a while to load a project, and a file may not be in any.
      waits = next ? waits + 1 : 0
      if (waits > 40) say('C# JSX: only colors', 'The C# server has no project with this file.', severity.Warning)
      else if (waits > 0) say('C# JSX', 'Waiting for the C# server to load the project.', severity.Information, true)
    } catch (error) {
      if (status.detail !== error.message) log.error(error)
      say('C# JSX: only colors', error.message, severity.Warning)
      next = 10000
    }

    isChecking = false
    if (isChanged || next) check(isChanged ? 0 : next)
  }

  const check = delay => {
    clearTimeout(timer)
    timer = setTimeout(checkAll, delay)
  }

  const isCode = document => ['csjsx', 'csharp'].includes(document.languageId)
  check(0)
  server.onChange(() => check(0)).then(undefined, error => log.warn(error.message))
  return [
    { dispose: () => clearTimeout(timer) },
    vscode.workspace.onDidOpenTextDocument(document => vscode.languages.match(files, document) && check(0)),
    vscode.workspace.onDidChangeTextDocument(({ document }) => isCode(document) && check(250)),
    vscode.workspace.onDidCloseTextDocument(document => problems.delete(document.uri)),
    vscode.extensions.onDidChange(() => check(0)),
  ]
}

function problem({ span, id, message, isError }) {
  const found = new vscode.Diagnostic(range(span), message, vscode.DiagnosticSeverity[isError ? 'Error' : 'Warning'])
  return Object.assign(found, { code: id, source: 'csjsx' })
}

const kinds = {
  ...vscode.CompletionItemKind,
  Delegate: vscode.CompletionItemKind.Class,
  ExtensionMethod: vscode.CompletionItemKind.Method,
  Local: vscode.CompletionItemKind.Variable,
  Namespace: vscode.CompletionItemKind.Module,
  Parameter: vscode.CompletionItemKind.Variable,
  RangeVariable: vscode.CompletionItemKind.Variable,
  Structure: vscode.CompletionItemKind.Struct,
}

function suggest(ask) {
  const html = suggestHtml()
  const provider = {
    async provideCompletionItems(document, position, token, { triggerCharacter: typed }) {
      const { answer } = await ask('completion', document, position, { typed }, token)
      if (!answer || token.isCancellationRequested) return
      const replaced = range(answer.span)
      const items = answer.items.map(({ label, kind, text, after, detail, filter, sort, isLikely }) => {
        const item = new vscode.CompletionItem(label, kinds[kind] ?? kinds.Text)
        const insertText = after == null ? text : new vscode.SnippetString().appendText(text).appendTabstop(0).appendText(after)
        return Object.assign(item, {
          insertText, range: replaced, detail: detail ?? undefined, filterText: filter ?? undefined, sortText: sort ?? undefined, preselect: isLikely,
          // As in C#, some signs choose what is marked and go on. Not when it may be a new name that someone writes.
          commitCharacters: after != null || answer.isNew ? undefined : ['.', ',', ';', '('],
          asked: { document, position },
        })
      })
      return new vscode.CompletionList([...items, ...answer.html ? await html.suggest(answer.html, position, typed) : []], answer.isIncomplete)
    },
    async resolveCompletionItem(item, token) {
      if (!item.asked) return item
      const { answer } = await ask('description', item.asked.document, item.asked.position, { name: item.label }, token)
      if (answer) {
        const [code, ...text] = answer.split(/\r?\n/)
        item.documentation = new vscode.MarkdownString().appendCodeblock(code, 'csharp').appendText(text.join('\n'))
      }
      return item
    },
  }
  return [html, vscode.languages.registerCompletionItemProvider(files, provider, '.', '<', '/', ' ', '"', '{', '(', '[', ':', '#')]
}

/** Asks what VS Code knows about HTML, by showing it the elements as a file of their own. */
function suggestHtml() {
  const scheme = 'csjsx-html'
  const documents = new Map()
  const provider = vscode.workspace.registerTextDocumentContentProvider(scheme, {
    provideTextDocumentContent: uri => documents.get(uri.path),
  })
  let count = 0
  return {
    dispose: () => provider.dispose(),
    async suggest(html, position, typed) {
      const uri = vscode.Uri.from({ scheme, path: `/${++count}.html` })
      documents.set(uri.path, html)
      try {
        const { items } = await vscode.commands.executeCommand('vscode.executeCompletionItemProvider', uri, position, typed)
        for (const item of items) {
          // An event has C# in it.
          const event = /^(on\w+)="/.exec(item.insertText?.value ?? '')
          if (event) item.insertText = new vscode.SnippetString(`${event[1]}={$1}`)
        }
        // The snippets are HTML comments.
        return items.filter(item => item.kind !== vscode.CompletionItemKind.Snippet)
      } finally {
        documents.delete(uri.path)
      }
    },
  }
}
