import { format, parseISO } from 'date-fns'
import { sv } from 'date-fns/locale/sv'
import { useId, useState } from 'react'
import type { OrdersIndex } from '../models.ts'
import './Index.css'

const statusText = { new: 'Ny', shipped: 'Skickad' }

export default function Index({ orders }: OrdersIndex) {
  const [filter, setFilter] = useState('')
  const filterId = useId()
  const visible = orders.filter(o => o.customer.toLowerCase().includes(filter.toLowerCase()))

  return (
    <main>
      <title>Ordrar</title>
      <h1>Ordrar</h1>
      <label htmlFor={filterId}>Sök kund</label>
      <input id={filterId} value={filter} onChange={e => setFilter(e.target.value)} />
      <table>
        <thead>
          <tr><th>Kund</th><th>Lagd</th><th>Status</th><th>Summa</th><th>Notering</th></tr>
        </thead>
        <tbody>
          {visible.map(o => (
            <tr key={o.id}>
              <td>{o.customer}</td>
              <td>{format(parseISO(o.placed), 'd MMMM yyyy', { locale: sv })}</td>
              <td>{statusText[o.status]}</td>
              <td>{o.total.toFixed(2).replace('.', ',')} kr</td>
              <td>{o.note}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <p>Visar {visible.length} av {orders.length}</p>
    </main>
  )
}
