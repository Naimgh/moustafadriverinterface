import { describe, expect, it } from 'vitest';
import { activeItem, navFor } from './navItems';

describe('navigation', () => {
  it('hides admin pages from staff', () => {
    const staff = navFor(false).map((i) => i.path);
    expect(staff).toEqual(['/', '/orders', '/search', '/import', '/settlements']);
    expect(navFor(true)).toHaveLength(8);
  });

  it('finds the active page, with home matching only itself', () => {
    const items = navFor(true);
    expect(activeItem('/', items)?.path).toBe('/');
    expect(activeItem('/orders', items)?.path).toBe('/orders');
    expect(activeItem('/orders/12', items)?.path).toBe('/orders');
    expect(activeItem('/unknown', items)).toBeUndefined();
  });
});
