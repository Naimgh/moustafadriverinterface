import { Alert, Box, Button, CircularProgress, Stack } from '@mui/material';
import { Navigate, Route, Routes } from 'react-router';
import { useAuth } from './auth/AuthContext';
import { AppLayout } from './layout/AppLayout';
import { navItems } from './layout/navItems';
import type { ReactNode } from 'react';
import type { Me } from './api/types';
import { ComingSoon } from './pages/ComingSoon';
import { DriversPage } from './pages/DriversPage';
import { HomePage } from './pages/HomePage';
import { ImportPage } from './pages/ImportPage';
import { OrdersPage } from './pages/OrdersPage';
import { SearchPage } from './pages/SearchPage';
import { SettlementsPage } from './pages/SettlementsPage';
import { LoginPage } from './pages/LoginPage';
import { SettingsPage } from './pages/SettingsPage';
import { SetupPage } from './pages/SetupPage';
import { UsersPage } from './pages/UsersPage';

/** Screens already moved to the new app; the rest show "being built". */
function screenFor(path: string, title: string, me: Me): ReactNode {
  switch (path) {
    case '/':
      return <HomePage me={me} />;
    case '/settings':
      return <SettingsPage />;
    case '/drivers':
      return <DriversPage me={me} />;
    case '/orders':
      return <OrdersPage me={me} />;
    case '/search':
      return <SearchPage me={me} />;
    case '/import':
      return <ImportPage me={me} />;
    case '/settlements':
      return <SettlementsPage me={me} />;
    case '/users':
      return <UsersPage me={me} />;
    default:
      return <ComingSoon title={title} />;
  }
}

export function App() {
  const { state, reload } = useAuth();

  if (state.kind === 'loading') {
    return (
      <Box sx={{ minHeight: '100vh', display: 'grid', placeItems: 'center' }}>
        <CircularProgress aria-label="عم يحمّل" />
      </Box>
    );
  }

  if (state.kind === 'error') {
    return (
      <Box sx={{ minHeight: '100vh', display: 'grid', placeItems: 'center', p: 2 }}>
        <Stack spacing={2} alignItems="center">
          <Alert severity="error">{state.message}</Alert>
          <Button variant="outlined" onClick={() => void reload()}>جرّب مرّة تانية</Button>
        </Stack>
      </Box>
    );
  }

  if (state.kind === 'setup') return <SetupPage status={state.status} />;
  if (state.kind === 'signedOut') return <LoginPage />;

  const { me } = state;
  return (
    <Routes>
      <Route element={<AppLayout me={me} />}>
        {navItems.map((item) => (
          <Route
            key={item.path}
            path={item.path}
            element={item.adminOnly && !me.isAdmin ? <Navigate to="/" replace /> : screenFor(item.path, item.title, me)}
          />
        ))}
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>
  );
}
