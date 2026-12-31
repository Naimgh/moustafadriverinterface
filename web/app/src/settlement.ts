import type { SettlementRow } from './api/types';

/** "Still owed" for the day: what unsettled drivers owe plus what settled drivers left short (or over). */
export function stillOwed(rows: SettlementRow[]): number {
  return round2(rows.reduce((sum, r) => sum + (r.isSettled ? r.settled?.balance ?? 0 : r.due), 0));
}

export function totals(rows: SettlementRow[]) {
  return {
    collected: round2(rows.reduce((s, r) => s + r.summary.deliveredAmount, 0)),
    commission: round2(rows.reduce((s, r) => s + r.summary.deliveredCommission, 0)),
    received: round2(rows.reduce((s, r) => s + (r.settled?.amountReceived ?? 0), 0)),
    owed: stillOwed(rows),
    settled: rows.filter((r) => r.isSettled).length,
  };
}

/** The difference shown while closing: due − received. */
export function difference(due: number, received: number | null): number | null {
  return received === null ? null : round2(due - received);
}

function round2(value: number): number {
  return Math.round(value * 100) / 100;
}
