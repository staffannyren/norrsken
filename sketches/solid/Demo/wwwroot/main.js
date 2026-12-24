import { dotnet } from './_framework/dotnet.js'
import { connect } from './dom.js'

const { getAssemblyExports, runMain } = await dotnet.create()
const { Demo } = await getAssemblyExports('Demo')
connect(Demo.BrowserDom.Dispatch)
await runMain()
