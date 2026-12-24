import { MetaProvider } from '@solidjs/meta'
import { createComponent, type Component } from 'solid-js'

/** The tree must be the same in the browser as on the server, or Solid can't find the elements to take over. */
export const Page = (component: Component<any>, props: any) =>
  createComponent(MetaProvider, {
    get children() {
      return createComponent(component, props)
    },
  })
