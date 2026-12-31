import { describe, expect, it } from 'vitest';
import type { ParseResult } from './api/types';
import { blockingReason, commitRows, initialChoices, NEW_AREA, normalize, planRows } from './importPlan';

const result: ParseResult = {
  files: [{
    fileName: 'list.pdf', date: '2026-01-10', footerCount: 2, footerTotal: 25.5, rowsTotal: 25.5, warnings: [],
    rows: [
      { no: 1, issueNum: '100231', client: 'Shop', customer: 'Ali', phone: '70123451', address: 'Hamra  Beirut', amount: 10, driver: 'Test Driver' },
      { no: 2, issueNum: '100232', client: 'Shop', customer: 'Sara', phone: '70123452', address: 'Verdun', amount: 15.5, driver: 'Test Driver' },
    ],
  }],
  areaMatches: { 'hamra beirut': 3, verdun: null },
  driverMatches: { 'test driver': 7 },
  existingReferences: ['100232'],
};

describe('import plan', () => {
  it('normalizes like the server', () => {
    expect(normalize('  Hamra   Beirut ')).toBe('hamra beirut');
  });

  it('starts from the matches and leaves out already-imported orders', () => {
    const rows = planRows(result);
    const choices = initialChoices(result, '2026-01-01');
    expect(rows.map((r) => r.duplicate)).toEqual([false, true]);
    expect(choices.skipped.has(rows[1].key)).toBe(true);
    expect(choices.drivers['test driver']).toBe('7');
    expect(blockingReason(rows, choices)).toBeNull(); // the only selected row has area and driver
  });

  it('explains what is missing, and builds the commit with a new area', () => {
    const rows = planRows(result);
    const choices = initialChoices(result, '2026-01-01');
    choices.skipped.clear();
    expect(blockingReason(rows, choices)).toBe('في عناوين بلا منطقة (خطوة 3).');

    choices.areas.verdun = NEW_AREA;
    expect(blockingReason(rows, choices)).toBeNull();
    const body = commitRows(rows, choices).map((r) => r.body);
    expect(body[0]).toMatchObject({ areaId: 3, newAreaName: null, driverId: 7, orderDate: '2026-01-10' });
    expect(body[1]).toMatchObject({ areaId: null, newAreaName: 'Verdun' });
  });
});
