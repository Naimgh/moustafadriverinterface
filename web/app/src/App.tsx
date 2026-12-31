import { Alert, Box, Button, CircularProgress, Stack } from '@mui/material';
import { Navigate, Route, Routes } from 'react-router';
import { useAuth } from './auth/AuthContext';
import { AppLayout } from './layout/AppLayout';
import { navItems } from './layout/navItems';
import { ComingSoon } from './pages/ComingSoon';
import { LoginPage } from './pages/LoginPage';
import { SetupPage } from './pages/SetupPage';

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
            element={item.adminOnly && !me.isAdmin ? <Navigate to="/" replace /> : <ComingSoon title={item.title} />}
          />
        ))}
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>
  );
}
