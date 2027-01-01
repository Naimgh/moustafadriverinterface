import { describe, expect, it } from 'vitest';
import { money, parseNumber } from './format';

describe('format', () => {
  it('shows money like the current app', () => {
    expect(money(1.5, { currencySymbol: '$' })).toBe('1.5 $');
    expect(money(2, { currencySymbol: '$' })).toBe('2 $');
    expect(money(1625.9, { currencySymbol: 'ل.ل' })).toBe('1,625.9 ل.ل');
  });

  it('reads typed numbers, Arabic digits too', () => {
    expect(parseNumber('1.5')).toBe(1.5);
    expect(parseNumber('١٫٥')).toBe(1.5);
    expect(parseNumber('2,25')).toBe(2.25);
    expect(parseNumber('')).toBeNull();
    expect(parseNumber('abc')).toBeNull();
  });
});
