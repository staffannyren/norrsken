import { render } from 'solid-js/web'
import { App } from './gen/demo/app.js'

render(() => App.root(), document.querySelector('#app')!)
