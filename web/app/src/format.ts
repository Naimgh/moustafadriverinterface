import type { Settings } from './api/types';

/** Money like the Blazor app: up to 2 decimals, then the currency symbol ("1.5 $"). */
export function money(amount: number, settings: Pick<Settings, 'currencySymbol'>): string {
  const text = new Intl.NumberFormat('en-US', { maximumFractionDigits: 2, useGrouping: true }).format(amount);
  return `${text} ${settings.currencySymbol}`;
}

/** Parses a typed number (accepts Arabic digits and a comma as decimal point). null when empty or invalid. */
export function parseNumber(text: string): number | null {
  const western = text
    .trim()
    .replace(/[٠-٩]/g, (d) => String(d.charCodeAt(0) - 0x0660))
    .replace('٫', '.')
    .replace(',', '.');
  if (western === '') return null;
  const value = Number(western);
  return Number.isFinite(value) ? value : null;
}
