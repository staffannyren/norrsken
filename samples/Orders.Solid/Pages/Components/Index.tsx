import {
  createCombobox, createDialog, createDisclosure, createListbox, createMenu, createPopover, createTabs, createTooltip,
} from '@norrsken/headless/solid'
import { Title } from '@solidjs/meta'
import { createMemo, createSignal, For, Show } from 'solid-js'
import type { ComponentsIndex, Customer } from '../models.ts'
import './Index.css'

const statuses = { all: 'Alla', new: 'Nya', shipped: 'Skickade' }

export default function Index(props: ComponentsIndex) {
  return (
    <main>
      <Title>Komponenter</Title>
      <h1>Komponenter</h1>
      <OrderMenu />
      <NewCustomer />
      <Filter />
      <Status />
      <CustomerField customers={props.customers} />
      <Details />
      <Terms />
    </main>
  )
}

function OrderMenu() {
  const [done, setDone] = createSignal('Inget än')
  const menu = createMenu()
  const remove = createDialog({ isAlert: true })

  return (
    <section>
      <h2>Meny och fråga</h2>
      <button {...menu.button}>Mer</button>
      <div {...menu.list}>
        <button {...menu.item()} onClick={() => setDone('Kopierad')}>Kopiera</button>
        <button {...menu.item()} onClick={() => setDone('Utskriven')}>Skriv ut</button>
        <button {...menu.item(true)} onClick={() => setDone('Arkiverad')}>Arkivera</button>
        <button {...menu.item()} onClick={remove.open}>Ta bort</button>
      </div>
      <dialog {...remove.element}>
        <h3 {...remove.title}>Ta bort ordern?</h3>
        <p {...remove.description}>Det går inte att ångra.</p>
        <button {...remove.closeButton}>Avbryt</button>
        <button type="button" onClick={() => { setDone('Borttagen'); remove.close() }}>Ja, ta bort</button>
      </dialog>
      <p role="status">{done()}</p>
    </section>
  )
}

function NewCustomer() {
  const dialog = createDialog()

  return (
    <section>
      <h2>Dialog</h2>
      <button {...dialog.openButton}>Ny kund</button>
      <dialog {...dialog.element}>
        <h3 {...dialog.title}>Ny kund</h3>
        <label>Namn <input /></label>
        <button {...dialog.closeButton}>Stäng</button>
      </dialog>
    </section>
  )
}

function Filter() {
  const popover = createPopover()
  const tooltip = createTooltip()

  return (
    <section>
      <h2>Popover och tooltip</h2>
      <button {...popover.button}>Filter</button>
      <div {...popover.panel}>
        <label><input type="checkbox" /> Bara obetalda</label>
      </div>
      <button type="button" {...tooltip.trigger}>?</button>
      <div {...tooltip.tip}>Visar bara vissa ordrar</div>
    </section>
  )
}

function Status() {
  const [status, setStatus] = createSignal<keyof typeof statuses>('all')
  const listbox = createListbox({ value: status, onChange: setStatus })

  return (
    <section>
      <h2>Lista</h2>
      <label {...listbox.label}>Status</label>
      <button {...listbox.button}>{statuses[status()]}</button>
      <div {...listbox.list}>
        <div {...listbox.option('all')}>Alla</div>
        <div {...listbox.option('new')}>Nya</div>
        <div {...listbox.option('shipped')}>Skickade</div>
      </div>
    </section>
  )
}

function CustomerField(props: { customers: Customer[] }) {
  const [customer, setCustomer] = createSignal<string | null>('k3')
  const combobox = createCombobox({
    value: customer,
    onChange: setCustomer,
    text: id => props.customers.find(c => c.id === id)!.name,
  })
  const found = createMemo(() =>
    props.customers.filter(c => c.name.toLowerCase().includes(combobox.query.toLowerCase())))

  return (
    <section>
      <h2>Combobox</h2>
      <label {...combobox.label}>Kund</label>
      <input {...combobox.input} />
      <button {...combobox.button} aria-label="Visa alla kunder">▾</button>
      <div {...combobox.list}>
        <For each={found()}>
          {c => <div {...combobox.option(c.id, c.city === 'Umeå')}>{c.name}, {c.city}</div>}
        </For>
        <Show when={found().length === 0}><p>Ingen kund heter så</p></Show>
      </div>
      <p>Vald: {customer() ?? 'ingen'}</p>
    </section>
  )
}

function Details() {
  const tabs = createTabs({ defaultValue: 'delivery' })

  return (
    <section>
      <h2>Flikar</h2>
      <div {...tabs.list} aria-label="Order">
        <button {...tabs.tab('delivery')}>Leverans</button>
        <button {...tabs.tab('payment')}>Betalning</button>
        <button {...tabs.tab('returns', true)}>Returer</button>
        <button {...tabs.tab('history')}>Historik</button>
      </div>
      <div {...tabs.panel('delivery')}>Skickas i morgon</div>
      <div {...tabs.panel('payment')}>Faktura, 30 dagar</div>
      <div {...tabs.panel('returns')}>Inga returer</div>
      <div {...tabs.panel('history')}>Lagd i går</div>
    </section>
  )
}

function Terms() {
  const terms = createDisclosure()

  return (
    <section>
      <h2>Disclosure</h2>
      <button {...terms.button}>{terms.isOpen ? 'Dölj villkor' : 'Visa villkor'}</button>
      <div {...terms.panel}>Öppet köp i 30 dagar.</div>
    </section>
  )
}
