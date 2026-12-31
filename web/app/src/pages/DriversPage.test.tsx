import { CacheProvider } from '@emotion/react';
import { ThemeProvider } from '@mui/material';
import { render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Me } from '../api/types';
import { resetForTests } from '../api/client';
import { ConfirmProvider } from '../components/ConfirmDialog';
import { NotifyProvider } from '../components/Notify';
import { rtlCache, theme } from '../theme';
import { DriversPage } from './DriversPage';

const me: Me = {
  id: '1', userName: 'admin', fullName: 'Admin', isAdmin: true, today: '2026-12-31',
  settings: { companyName: 'Co', currencyCode: 'USD', currencySymbol: '$', defaultDeliveryFee: 1.5, timeZone: 'Asia/Beirut' },
};

afterEach(() => {
  vi.unstubAllGlobals();
  resetForTests();
});

function renderPage() {
  return render(
    <CacheProvider value={rtlCache}>
      <ThemeProvider theme={theme}>
        <NotifyProvider>
          <ConfirmProvider>
            <DriversPage me={me} />
          </ConfirmProvider>
        </NotifyProvider>
      </ThemeProvider>
    </CacheProvider>,
  );
}

describe('DriversPage', () => {
  it('lists active drivers with the default or their own commission', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify([
      { id: 1, name: 'Mostafa', phone: '70000001', notes: null, commissionPerOrder: null, isActive: true },
      { id: 2, name: 'Hassan', phone: '70000002', notes: 'night', commissionPerOrder: 2.25, isActive: true },
      { id: 3, name: 'Old', phone: '70000003', notes: null, commissionPerOrder: null, isActive: false },
    ]), { status: 200, headers: { 'Content-Type': 'application/json' } })));

    renderPage();

    await waitFor(() => expect(screen.getAllByText('Mostafa').length).toBeGreaterThan(0));
    expect(screen.getAllByText(/1\.5 \$/).length).toBeGreaterThan(0);
    expect(screen.getAllByText(/2\.25 \$/).length).toBeGreaterThan(0);
    expect(screen.queryByText('Old')).toBeNull(); // stopped drivers are hidden by default
  });

  it('shows the empty message', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response('[]', { status: 200, headers: { 'Content-Type': 'application/json' } })));
    renderPage();
    await waitFor(() => expect(screen.getByText(/لسا ما في درايفرية/)).toBeTruthy());
  });
});
