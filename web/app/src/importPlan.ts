import type { ParseResult, TaskListRow } from './api/types';

/** Same as ImportService.Normalize on the server: trim, lower case, single spaces. */
export function normalize(text: string | null | undefined): string {
  return (text ?? '').trim().toLowerCase().split(' ').filter(Boolean).join(' ');
}

export const NEW_AREA = 'new';

export interface PlanRow {
  key: string;
  fileIndex: number;
  row: TaskListRow;
  duplicate: boolean;
}

export interface Choices {
  fileDates: string[];
  drivers: Record<string, string>; // normalized driver name → driver id ('' = not chosen)
  areas: Record<string, string>; // normalized address → area id, NEW_AREA, or ''
  skipped: Set<string>;
}

export function planRows(result: ParseResult): PlanRow[] {
  const existing = new Set(result.existingReferences);
  return result.files.flatMap((file, fileIndex) =>
    file.rows.map((row) => ({ key: `${fileIndex}:${row.no}:${row.issueNum}`, fileIndex, row, duplicate: existing.has(row.issueNum) })),
  );
}

/** Starting choices: the server's matches, file dates, and already-imported orders left out. */
export function initialChoices(result: ParseResult, fallbackDay: string): Choices {
  const drivers: Record<string, string> = {};
  for (const [key, id] of Object.entries(result.driverMatches)) drivers[key] = id ? String(id) : '';
  const areas: Record<string, string> = {};
  for (const [key, id] of Object.entries(result.areaMatches)) areas[key] = id ? String(id) : '';
  return {
    fileDates: result.files.map((f) => f.date ?? fallbackDay),
    drivers,
    areas,
    skipped: new Set(planRows(result).filter((r) => r.duplicate).map((r) => r.key)),
  };
}

/** Why the import button is off, or null when everything is ready. */
export function blockingReason(rows: PlanRow[], choices: Choices): string | null {
  const selected = rows.filter((r) => !choices.skipped.has(r.key));
  if (selected.length === 0) return 'ما في طلبيات محدّدة للاستيراد.';
  if (choices.fileDates.some((d, i) => !d && selected.some((r) => r.fileIndex === i))) return 'اختار اليوم لكل ملف.';
  if (selected.some((r) => !choices.drivers[normalize(r.row.driver)])) return 'اختار الدرايفر (خطوة 2).';
  if (selected.some((r) => !choices.areas[normalize(r.row.address)])) return 'في عناوين بلا منطقة (خطوة 3).';
  return null;
}

/** The body of POST /imports/commit for the selected rows (same order as `rows`). */
export function commitRows(rows: PlanRow[], choices: Choices) {
  return rows
    .filter((r) => !choices.skipped.has(r.key))
    .map((r) => {
      const area = choices.areas[normalize(r.row.address)];
      return {
        key: r.key,
        body: {
          row: r.row,
          orderDate: choices.fileDates[r.fileIndex],
          areaId: area && area !== NEW_AREA ? Number(area) : null,
          newAreaName: area === NEW_AREA ? r.row.address.trim().slice(0, 100) : null,
          driverId: Number(choices.drivers[normalize(r.row.driver)]),
        },
      };
    });
}
