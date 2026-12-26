import { createEditable, createSorting } from '@norrsken/headless/solid'
import { Title } from '@solidjs/meta'
import { format, parseISO } from 'date-fns'
import { sv } from 'date-fns/locale/sv'
import { createMemo, createSignal, createUniqueId, For } from 'solid-js'
import { createStore } from 'solid-js/store'
import type { OrderRow, OrdersIndex } from '../models.ts'
import './Index.css'

const statusText = { new: 'Ny', shipped: 'Skickad' }

const columns = { customer: 'Kund', placed: 'Lagd', status: 'Status', total: 'Summa' }
type Column = keyof typeof columns

const compare: Record<Column, (a: OrderRow, b: OrderRow) => number> = {
  customer: (a, b) => a.customer.localeCompare(b.customer, 'sv'),
  placed: (a, b) => a.placed.localeCompare(b.placed),
  status: (a, b) => a.status.localeCompare(b.status),
  total: (a, b) => a.total - b.total,
}

export default function Index(props: OrdersIndex) {
  const [orders, setOrders] = createStore(props.orders)
  const [filter, setFilter] = createSignal('')
  const filterId = createUniqueId()
  const visible = createMemo(() =>
    orders.filter(o => o.customer.toLowerCase().includes(filter().toLowerCase())))
  const sorting = createSorting<Column>({
    defaultValue: { column: 'placed', isDescending: false },
    onChange({ column, isDescending }) {
      const sorted = orders.toSorted(compare[column])
      setOrders(isDescending ? sorted.reverse() : sorted)
    },
  })

  return (
    <main>
      <Title>Ordrar</Title>
      <h1>Ordrar</h1>
      <label for={filterId}>Sök kund</label>
      <input id={filterId} value={filter()} onInput={e => setFilter(e.currentTarget.value)} />
      <table>
        <thead>
          <tr>
            <For each={Object.keys(columns) as Column[]}>
              {column => (
                <th {...sorting.header(column)}>
                  <button {...sorting.button(column)}>{columns[column]}</button>
                </th>
              )}
            </For>
            <th scope="col">Notering</th>
          </tr>
        </thead>
        <tbody>
          <For each={visible()}>
            {o => <Row order={o} onChange={changes => setOrders(other => other.id === o.id, changes)} />}
          </For>
        </tbody>
      </table>
      <p role="status">
        Visar {visible().length} av {orders.length}. Sorterat på {columns[sorting.column!]},{' '}
        {sorting.isDescending ? 'fallande' : 'stigande'}.
      </p>
    </main>
  )
}

function Row(props: { order: OrderRow; onChange: (changes: Partial<OrderRow>) => void }) {
  const total = createEditable({
    value: () => String(props.order.total),
    onSave: text => props.onChange({ total: Number(text) }),
  })
  const note = createEditable({
    value: () => props.order.note ?? '',
    onSave: text => props.onChange({ note: text.trim() }),
  })

  return (
    <tr>
      <th scope="row">{props.order.customer}</th>
      <td>{format(parseISO(props.order.placed), 'd MMMM yyyy', { locale: sv })}</td>
      <td>{statusText[props.order.status]}</td>
      <td class="total">
        {total.isEditing
          ? <input {...total.input} type="number" inputmode="decimal" min="0" step="0.01" required aria-label="Summa" />
          : <button {...total.button}>{props.order.total.toFixed(2).replace('.', ',')} kr</button>}
      </td>
      <td class="note">
        {note.isEditing
          ? <input {...note.input} aria-label="Notering" />
          : <button {...note.button}>{props.order.note || 'Lägg till notering'}</button>}
      </td>
    </tr>
  )
}
