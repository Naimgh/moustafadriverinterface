import { Alert, Button, Stack, TextField } from '@mui/material';
import { useState, type FormEvent } from 'react';
import type { SetupStatus } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { AuthCard } from './AuthCard';

/** First run: create the admin. On AWS this needs the one-time key from SSM Parameter Store. */
export function SetupPage({ status }: { status: SetupStatus }) {
  const { setup } = useAuth();
  const [fullName, setFullName] = useState('');
  const [userName, setUserName] = useState('');
  const [password, setPassword] = useState('');
  const [confirm, setConfirm] = useState('');
  const [setupKey, setSetupKey] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  if (status.setupDisabled) {
    return (
      <AuthCard title="إعداد أوّل مرّة">
        <Alert severity="warning">إنشاء المدير الأوّل مقفول على هالسيرفر.</Alert>
      </AuthCard>
    );
  }

  const mismatch = confirm.length > 0 && confirm !== password;

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (password !== confirm) return;
    setError(null);
    setBusy(true);
    try {
      await setup(fullName.trim(), userName.trim(), password, status.needsSetupKey ? setupKey.trim() : undefined);
    } catch (e) {
      setError((e as Error).message);
      setBusy(false);
    }
  }

  return (
    <AuthCard
      title="أهلا! اعمل حساب المدير"
      subtitle="هيدي الصفحة بتطلع مرّة وحدة بس. المدير بيقدر بعدين يزيد موظفين من صفحة المستخدمين."
    >
      <form onSubmit={submit} noValidate>
        <Stack spacing={2}>
          {error && <Alert severity="error">{error}</Alert>}
          {status.needsSetupKey && (
            <TextField
              label="مفتاح الإعداد" value={setupKey} onChange={(e) => setSetupKey(e.target.value)} required fullWidth
              autoComplete="off" slotProps={{ htmlInput: { dir: 'ltr' } }}
              helperText="بتلاقيه بـ AWS: Systems Manager ← Parameter Store ← /delivery-tracker/…/setup-key"
            />
          )}
          <TextField label="الاسم الكامل" value={fullName} onChange={(e) => setFullName(e.target.value)} required fullWidth autoFocus />
          <TextField
            label="اسم المستخدم (إنكليزي)" value={userName} onChange={(e) => setUserName(e.target.value)} required fullWidth
            autoComplete="username" slotProps={{ htmlInput: { dir: 'ltr' } }}
          />
          <TextField
            label="كلمة السر (6 أحرف على الأقل)" type="password" value={password} onChange={(e) => setPassword(e.target.value)}
            required fullWidth autoComplete="new-password"
          />
          <TextField
            label="أعد كلمة السر" type="password" value={confirm} onChange={(e) => setConfirm(e.target.value)}
            required fullWidth autoComplete="new-password" error={mismatch} helperText={mismatch ? 'كلمتين السر مش متل بعض.' : ' '}
          />
          <Button
            type="submit" variant="contained" size="large"
            disabled={busy || !fullName || !userName || password.length < 6 || password !== confirm || (status.needsSetupKey && !setupKey)}
          >
            {busy ? 'لحظة…' : 'اعمل الحساب وفوت'}
          </Button>
        </Stack>
      </form>
    </AuthCard>
  );
}
