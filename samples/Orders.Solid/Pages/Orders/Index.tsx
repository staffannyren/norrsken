import { Title } from '@solidjs/meta'
import { format, parseISO } from 'date-fns'
import { sv } from 'date-fns/locale/sv'
import { createMemo, createSignal, createUniqueId, For } from 'solid-js'
import type { OrdersIndex } from '../models.ts'
import './Index.css'

const statusText = { new: 'Ny', shipped: 'Skickad' }

export default function Index(props: OrdersIndex) {
  const [filter, setFilter] = createSignal('')
  const filterId = createUniqueId()
  const visible = createMemo(() =>
    props.orders.filter(o => o.customer.toLowerCase().includes(filter().toLowerCase())))

  return (
    <main>
      <Title>Ordrar</Title>
      <h1>Ordrar</h1>
      <label for={filterId}>Sök kund</label>
      <input id={filterId} value={filter()} onInput={e => setFilter(e.currentTarget.value)} />
      <table>
        <thead>
          <tr><th>Kund</th><th>Lagd</th><th>Status</th><th>Summa</th><th>Notering</th></tr>
        </thead>
        <tbody>
          <For each={visible()}>
            {o => (
              <tr>
                <td>{o.customer}</td>
                <td>{format(parseISO(o.placed), 'd MMMM yyyy', { locale: sv })}</td>
                <td>{statusText[o.status]}</td>
                <td>{o.total.toFixed(2).replace('.', ',')} kr</td>
                <td>{o.note}</td>
              </tr>
            )}
          </For>
        </tbody>
      </table>
      <p>Visar {visible().length} av {props.orders.length}</p>
    </main>
  )
}
