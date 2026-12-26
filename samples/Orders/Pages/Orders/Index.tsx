import { useEditable, useSorting } from '@norrsken/headless/react'
import { format, parseISO } from 'date-fns'
import { sv } from 'date-fns/locale/sv'
import { useId, useState } from 'react'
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
  const [orders, setOrders] = useState(props.orders)
  const [filter, setFilter] = useState('')
  const filterId = useId()
  const visible = orders.filter(o => o.customer.toLowerCase().includes(filter.toLowerCase()))
  const sorting = useSorting<Column>({
    defaultValue: { column: 'placed', isDescending: false },
    onChange({ column, isDescending }) {
      const sorted = orders.toSorted(compare[column])
      setOrders(isDescending ? sorted.reverse() : sorted)
    },
  })

  return (
    <main>
      <title>Ordrar</title>
      <h1>Ordrar</h1>
      <label htmlFor={filterId}>Sök kund</label>
      <input id={filterId} value={filter} onChange={e => setFilter(e.target.value)} />
      <table>
        <thead>
          <tr>
            {(Object.keys(columns) as Column[]).map(column => (
              <th key={column} {...sorting.header(column)}>
                <button {...sorting.button(column)}>{columns[column]}</button>
              </th>
            ))}
            <th scope="col">Notering</th>
          </tr>
        </thead>
        <tbody>
          {visible.map(o => (
            <Row
              key={o.id}
              order={o}
              onChange={changed => setOrders(orders => orders.map(o => (o.id === changed.id ? changed : o)))}
            />
          ))}
        </tbody>
      </table>
      <p role="status">
        Visar {visible.length} av {orders.length}. Sorterat på {columns[sorting.column!]},{' '}
        {sorting.isDescending ? 'fallande' : 'stigande'}.
      </p>
    </main>
  )
}

function Row({ order, onChange }: { order: OrderRow; onChange: (order: OrderRow) => void }) {
  const total = useEditable({
    value: String(order.total),
    onSave: text => onChange({ ...order, total: Number(text) }),
  })
  const note = useEditable({
    value: order.note ?? '',
    onSave: text => onChange({ ...order, note: text.trim() }),
  })

  return (
    <tr>
      <th scope="row">{order.customer}</th>
      <td>{format(parseISO(order.placed), 'd MMMM yyyy', { locale: sv })}</td>
      <td>{statusText[order.status]}</td>
      <td className="total">
        {total.isEditing
          ? <input {...total.input} type="number" inputMode="decimal" min="0" step="0.01" required aria-label="Summa" />
          : <button {...total.button}>{order.total.toFixed(2).replace('.', ',')} kr</button>}
      </td>
      <td className="note">
        {note.isEditing
          ? <input {...note.input} aria-label="Notering" />
          : <button {...note.button}>{order.note || 'Lägg till notering'}</button>}
      </td>
    </tr>
  )
}
