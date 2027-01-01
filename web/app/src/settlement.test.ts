import { describe, expect, it } from 'vitest';
import type { SettlementRow } from './api/types';
import { difference, stillOwed, totals } from './settlement';

const row = (over: Partial<SettlementRow>): SettlementRow => ({
  driverId: 1, driverName: 'D', driverPhone: '1', dayNet: 0, carried: 0, due: 0, isSettled: false, hasOpenOrders: false,
  canReopen: false, settled: null,
  summary: { total: 0, assigned: 0, delivered: 0, returned: 0, deliveredAmount: 0, deliveredCommission: 0, net: 0 },
  ...over,
});

describe('settlement helpers', () => {
  it('still owed = due of open drivers + balance of closed ones', () => {
    const rows = [
      row({ due: 22.5 }),
      row({ isSettled: true, due: 13, settled: { balance: 2.5 } as SettlementRow['settled'] }),
      row({ isSettled: true, due: 10, settled: { balance: -1 } as SettlementRow['settled'] }),
    ];
    expect(stillOwed(rows)).toBe(24);
    expect(totals(rows).settled).toBe(2);
  });

  it('shows the difference while closing', () => {
    expect(difference(22.5, 20)).toBe(2.5);
    expect(difference(13, 14)).toBe(-1);
    expect(difference(13, null)).toBeNull();
  });
});
