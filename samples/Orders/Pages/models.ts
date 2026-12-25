// Made from the view models in C# when the app runs in Development. Changes in this file are lost.

export type OrdersIndex = {
  orders: OrderRow[]
}

export type OrderRow = {
  id: number
  customer: string
  total: number
  status: OrderStatus
  placed: string
  note: string | null
}

export type OrderStatus = 'new' | 'shipped'
