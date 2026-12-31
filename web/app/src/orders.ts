import type { DaySummary, Order, OrderStatus } from './api/types';

export const statusLabel: Record<OrderStatus, string> = {
  Assigned: 'قيد التوصيل',
  Delivered: 'وصلت',
  Returned: 'رجعت',
};

export const statusColor: Record<OrderStatus, 'warning' | 'success' | 'error'> = {
  Assigned: 'warning',
  Delivered: 'success',
  Returned: 'error',
};

export const statuses: OrderStatus[] = ['Assigned', 'Delivered', 'Returned'];

/** Same rules as DaySummary in the Core: money counts only delivered orders. */
export function summarize(orders: Order[]): DaySummary {
  const delivered = orders.filter((o) => o.status === 'Delivered');
  const deliveredAmount = round2(delivered.reduce((sum, o) => sum + o.amount, 0));
  const deliveredCommission = round2(delivered.reduce((sum, o) => sum + o.commission, 0));
  return {
    total: orders.length,
    assigned: orders.filter((o) => o.status === 'Assigned').length,
    delivered: delivered.length,
    returned: orders.filter((o) => o.status === 'Returned').length,
    deliveredAmount,
    deliveredCommission,
    net: round2(deliveredAmount - deliveredCommission),
  };
}

/** Quick filter on the day list: phone digits, name or order number. */
export function matchesText(order: Order, text: string): boolean {
  const t = text.trim().toLowerCase();
  if (!t) return true;
  const digits = t.replace(/[^\d]/g, '');
  return (
    (digits.length >= 3 && order.customerPhone.includes(digits)) ||
    (order.customerName ?? '').toLowerCase().includes(t) ||
    (order.reference ?? '').toLowerCase().includes(t)
  );
}

/** yyyy-MM-dd plus or minus days, without time-zone surprises. */
export function addDays(day: string, days: number): string {
  const [y, m, d] = day.split('-').map(Number);
  const date = new Date(Date.UTC(y, m - 1, d + days));
  return date.toISOString().slice(0, 10);
}

function round2(value: number): number {
  return Math.round(value * 100) / 100;
}

/** A new random key for "the same create request" (safe retries). */
export function newRequestKey(): string {
  return typeof crypto !== 'undefined' && 'randomUUID' in crypto
    ? crypto.randomUUID()
    : `${Date.now()}-${Math.random().toString(16).slice(2)}`;
}
