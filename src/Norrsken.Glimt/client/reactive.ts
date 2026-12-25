// Signals: values that know who has read them. Reading one while something runs makes it run again when the value changes.

const enum State {
  Clean,
  /** Something further up has changed, but perhaps not what this one reads. */
  Check,
  Dirty,
}

interface Source<T> {
  value: T
  observers: Set<Computation<any>> | undefined
}

interface Owner {
  owned: Owner[]
  cleanups: (() => void)[]
  dispose?(): void
}

let observer: Computation<any> | undefined
let owner: Owner | undefined
let batches = 0
let flushing = false
let created = 0
let queue: Computation<any>[] = []

/** Something that is computed from sources: a memo, or an effect when nothing reads it. */
class Computation<T> implements Source<T>, Owner {
  value!: T
  observers: Set<Computation<any>> | undefined
  sources = new Set<Source<any>>()
  owned: Owner[] = []
  cleanups: (() => void)[] = []
  state = State.Dirty
  disposed = false
  /** What surrounds comes first, since it may remove what is in it. */
  readonly order = created++

  constructor(readonly compute: () => T, readonly isEffect: boolean) {}

  mark(state: State) {
    const before = this.state
    if (before >= state) return
    this.state = state
    if (before !== State.Clean) return
    if (this.isEffect) queue.push(this)
    else this.observers?.forEach(o => o.mark(State.Check))
  }

  refresh() {
    if (this.state === State.Check) {
      for (const source of this.sources) {
        if (source instanceof Computation) source.refresh()
        if ((this.state as State) === State.Dirty) break
      }
      if (this.state === State.Check) this.state = State.Clean
    }
    if (this.state === State.Dirty) this.run()
  }

  run() {
    this.reset()
    this.state = State.Clean
    const value = runWith(this, this, this.compute)
    if (value === this.value && !this.isEffect) return
    this.value = value
    this.observers?.forEach(o => o.mark(State.Dirty))
  }

  reset() {
    for (const source of this.sources) source.observers!.delete(this)
    this.sources.clear()
    release(this)
  }

  dispose() {
    this.disposed = true
    this.reset()
  }
}

function release(owner: Owner) {
  const { owned, cleanups } = owner
  owner.owned = []
  owner.cleanups = []
  for (const child of owned) child.dispose!()
  for (const cleanup of cleanups) untrack(cleanup)
}

function runWith<T>(newOwner: Owner | undefined, newObserver: Computation<any> | undefined, run: () => T) {
  const before = [owner, observer] as const
  owner = newOwner
  observer = newObserver
  try {
    return run()
  } finally {
    ;[owner, observer] = before
  }
}

function track(source: Source<any>) {
  if (!observer || observer.sources.has(source)) return
  observer.sources.add(source)
  ;(source.observers ??= new Set()).add(observer)
}

function flush() {
  if (flushing) return
  flushing = true
  const errors: unknown[] = []
  try {
    for (let rounds = 0; queue.length > 0; rounds++) {
      if (rounds > 1000) throw new Error('An effect keeps changing a signal that it reads itself.')
      const effects = queue.sort((a, b) => a.order - b.order)
      queue = []
      for (const effect of effects) {
        if (effect.disposed) continue
        try {
          effect.refresh()
        } catch (error) {
          errors.push(error)
        }
      }
    }
  } finally {
    queue = []
    flushing = false
  }
  if (errors.length > 0) throw errors[0]
}

export class Signal<T> implements Source<T> {
  observers: Set<Computation<any>> | undefined
  #value: T

  constructor(value: T) {
    this.#value = value
  }

  get value() {
    track(this)
    return this.#value
  }

  set value(value: T) {
    if (value === this.#value) return
    this.#value = value
    this.observers?.forEach(o => o.mark(State.Dirty))
    if (batches === 0) flush()
  }
}

export class Memo<T> {
  readonly #computation: Computation<T>

  constructor(compute: () => T) {
    this.#computation = new Computation(compute, false)
    owner?.owned.push(this.#computation)
    this.#computation.refresh()
  }

  get value() {
    this.#computation.refresh()
    track(this.#computation)
    return this.#computation.value
  }
}

export const signal = <T>(value: T) => new Signal(value)
export const memo = <T>(compute: () => T) => new Memo(compute)

/** Runs at once, and again when a signal that it read has changed. */
export function bind(run: () => void) {
  const effect = new Computation(run, true)
  effect.refresh()
  // Most of a page never changes, and needs nothing more.
  if (effect.sources.size > 0 || effect.owned.length > 0 || effect.cleanups.length > 0) owner?.owned.push(effect)
}

/** Runs when the page is in place, and again when a signal that it read has changed. */
export function effect(run: () => void) {
  const effect = new Computation(run, true)
  owner?.owned.push(effect)
  queue.push(effect)
  if (batches === 0) flush()
}

export const onCleanup = (cleanup: () => void) => void owner?.cleanups.push(cleanup)

export const untrack = <T>(run: () => T) => runWith(owner, undefined, run)

/** Makes several changes, and updates the page once. */
export function batch<T>(change: () => T) {
  batches++
  try {
    return change()
  } finally {
    if (--batches === 0) flush()
  }
}

/** Runs something that lives until the returned function is called. */
export function root<T>(run: () => T): [T, () => void] {
  const scope: Owner = { owned: [], cleanups: [] }
  return [runWith(scope, undefined, run), () => release(scope)]
}
