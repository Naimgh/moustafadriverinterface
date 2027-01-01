import { describe, expect, it } from 'vitest';
import type { Order } from './api/types';
import { addDays, matchesText, summarize } from './orders';

const order = (over: Partial<Order>): Order => ({
  id: 1, orderDate: '2026-01-10', reference: '100231', customerName: 'Ali Test', customerPhone: '71234567', areaId: 1,
  areaName: 'Hamra', address: null, amount: 10, driverId: 1, driverName: 'D', status: 'Assigned', commission: 1.5,
  notes: null, createdAt: '', deliveredAt: null, version: 1, ...over,
});

describe('orders helpers', () => {
  it('counts money only for delivered orders, like the server', () => {
    const s = summarize([
      order({ status: 'Delivered', amount: 10 }),
      order({ status: 'Delivered', amount: 15.5 }),
      order({ status: 'Returned', amount: 8 }),
      order({ status: 'Assigned', amount: 20 }),
    ]);
    expect(s).toEqual({ total: 4, assigned: 1, delivered: 2, returned: 1, deliveredAmount: 25.5, deliveredCommission: 3, net: 22.5 });
  });

  it('filters by phone digits, name or order number', () => {
    const o = order({});
    expect(matchesText(o, '2345')).toBe(true);
    expect(matchesText(o, 'ali')).toBe(true);
    expect(matchesText(o, '100231')).toBe(true);
    expect(matchesText(o, 'sara')).toBe(false);
    expect(matchesText(o, '')).toBe(true);
  });

  it('moves days across months and years', () => {
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01');
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
  });
});
