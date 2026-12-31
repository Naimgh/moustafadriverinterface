import { Alert, Button, Checkbox, FormControlLabel, Stack, TextField } from '@mui/material';
import { useState, type FormEvent } from 'react';
import { useAuth } from '../auth/AuthContext';
import { AuthCard } from './AuthCard';

export function LoginPage() {
  const { login } = useAuth();
  const [userName, setUserName] = useState('');
  const [password, setPassword] = useState('');
  const [rememberMe, setRememberMe] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    setError(null);
    setBusy(true);
    try {
      await login(userName.trim(), password, rememberMe);
    } catch (e) {
      setError((e as Error).message);
      setBusy(false);
    }
  }

  return (
    <AuthCard title="تسجيل الدخول">
      <form onSubmit={submit} noValidate>
        <Stack spacing={2}>
          {error && <Alert severity="error">{error}</Alert>}
          <TextField
            label="اسم المستخدم" value={userName} onChange={(e) => setUserName(e.target.value)}
            autoComplete="username" autoFocus required fullWidth slotProps={{ htmlInput: { dir: 'ltr' } }}
          />
          <TextField
            label="كلمة السر" type="password" value={password} onChange={(e) => setPassword(e.target.value)}
            autoComplete="current-password" required fullWidth
          />
          <FormControlLabel
            control={<Checkbox checked={rememberMe} onChange={(e) => setRememberMe(e.target.checked)} />}
            label="تذكّرني على هالجهاز"
          />
          <Button type="submit" variant="contained" size="large" disabled={busy || !userName || !password}>
            {busy ? 'لحظة…' : 'دخول'}
          </Button>
        </Stack>
      </form>
    </AuthCard>
  );
}
