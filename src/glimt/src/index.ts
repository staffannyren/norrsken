// What the classes and functions in the C# library Norrsken.Glimt are in the browser.

import { Title } from '@solidjs/meta'
import { createComponent, createMemo, createSignal, For, type Accessor, type JSX, type Setter } from 'solid-js'

export type View = JSX.Element
export type DomEvent = Event

/** Gives Solid's pair of functions the shape that C# expects. */
export class Signal<T> {
  readonly #get: Accessor<T>
  readonly #set: Setter<T>

  constructor(value: T) {
    [this.#get, this.#set] = createSignal(value)
  }

  get value() {
    return this.#get()
  }

  set value(value: T) {
    this.#set(() => value)
  }
}

export class Memo<T> {
  readonly #get: Accessor<T>

  constructor(compute: () => T) {
    this.#get = createMemo(compute)
  }

  get value() {
    return this.#get()
  }
}

export const signal = <T>(value: T) => new Signal(value)
export const memo = <T>(compute: () => T) => new Memo(compute)

/** C# has only null, but Solid's types want undefined for an attribute that is left out. */
export const attribute = <T>(value: T) => (value ?? undefined) as NonNullable<T> | undefined

/** Hides from Solid's compiler that a value may be constant, because the server can't know that it is. */
export const value = <T>(value: T) => value

/** Runs a component once, without subscribing the surrounding view to what it reads. */
export const component = (render: () => View) => createComponent(render, {})

export const list = <T>(items: () => Iterable<T>, render: (item: T) => View) =>
  createComponent(For<T[], View>, {
    get each() {
      return [...items()]
    },
    children: render,
  })

export const title = (children: View) => createComponent(Title, { children })
