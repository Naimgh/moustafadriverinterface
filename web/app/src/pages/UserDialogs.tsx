import {
  Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, MenuItem, Stack, TextField, Typography,
} from '@mui/material';
import { useEffect, useState, type FormEvent } from 'react';
import { api } from '../api/client';
import type { Role, UserRow } from '../api/types';

export const roleLabel: Record<Role, string> = { Admin: 'مدير', Staff: 'موظف' };
const roleHelp: Record<Role, string> = {
  Admin: 'كل شي: الدرايفرية، المستخدمين، الإعدادات، والتسكير.',
  Staff: 'الرئيسية، الطلبيات، البحث، الاستيراد، وشوفة التسكير.',
};

/** New user (user = null) or edit name and role. */
export function UserDialog({ open, user, onClose }: { open: boolean; user: UserRow | null; onClose: (saved: boolean) => void }) {
  const [fullName, setFullName] = useState('');
  const [userName, setUserName] = useState('');
  const [password, setPassword] = useState('');
  const [confirm, setConfirm] = useState('');
  const [role, setRole] = useState<Role>('Staff');
  const [touched, setTouched] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    if (!open) return;
    setFullName(user?.fullName ?? '');
    setUserName(user?.userName ?? '');
    setPassword('');
    setConfirm('');
    setRole(user?.role ?? 'Staff');
    setTouched(false);
    setError(null);
  }, [open, user]);

  const errors = {
    fullName: fullName.trim() ? null : 'الاسم مطلوب',
    userName: user || userName.trim() ? null : 'اسم المستخدم مطلوب',
    password: user ? null : password.length === 0 ? 'كلمة السر مطلوبة' : password.length < 6 ? '6 أحرف على الأقل' : null,
    confirm: user ? null : confirm !== password ? 'كلمتين السر مش متطابقين.' : null,
  };
  const valid = Object.values(errors).every((e) => !e);

  async function save(event: FormEvent) {
    event.preventDefault();
    setTouched(true);
    if (!valid) return;
    setSaving(true);
    setError(null);
    try {
      if (user) await api('PUT', `/users/${user.id}`, { fullName: fullName.trim(), role });
      else await api('POST', '/users', { fullName: fullName.trim(), userName: userName.trim(), password, role });
      onClose(true);
    } catch (e) {
      setError(`ما قدرنا نحفظ: ${(e as Error).message}`);
    } finally {
      setSaving(false);
    }
  }

  const show = (m: string | null, fallback = ' ') => (touched && m ? m : fallback);

  return (
    <Dialog open={open} onClose={() => onClose(false)} fullWidth maxWidth="xs">
      {/* autocomplete off: the browser must not fill in the admin's own login here */}
      <form onSubmit={save} noValidate autoComplete="off">
        <DialogTitle>{user ? 'تعديل مستخدم' : 'مستخدم جديد'}</DialogTitle>
        <DialogContent>
          <Stack spacing={1.5} sx={{ pt: 1 }}>
            {error && <Alert severity="error">{error}</Alert>}
            <TextField label="الاسم الكامل" value={fullName} onChange={(e) => setFullName(e.target.value)} required autoFocus
              error={touched && !!errors.fullName} helperText={show(errors.fullName)} slotProps={{ htmlInput: { maxLength: 100, autoComplete: 'off' } }} />
            {user ? (
              <Typography color="text.secondary">اسم المستخدم: <span dir="ltr">{user.userName}</span></Typography>
            ) : (
              <TextField label="اسم المستخدم (إنكليزي)" value={userName} onChange={(e) => setUserName(e.target.value)} required
                error={touched && !!errors.userName} helperText={show(errors.userName, 'بيستعمله ليفوت. أحرف إنكليزية وأرقام بس.')}
                slotProps={{ htmlInput: { dir: 'ltr', autoComplete: 'off', maxLength: 128 } }} />
            )}
            {!user && (
              <>
                <TextField label="كلمة السر" type="password" value={password} onChange={(e) => setPassword(e.target.value)} required
                  error={touched && !!errors.password} helperText={show(errors.password, '6 أحرف على الأقل')}
                  slotProps={{ htmlInput: { autoComplete: 'new-password' } }} />
                <TextField label="أعد كلمة السر" type="password" value={confirm} onChange={(e) => setConfirm(e.target.value)} required
                  error={touched && !!errors.confirm} helperText={show(errors.confirm)}
                  slotProps={{ htmlInput: { autoComplete: 'new-password' } }} />
              </>
            )}
            <TextField select label="الصلاحية" value={role} onChange={(e) => setRole(e.target.value as Role)} helperText={roleHelp[role]}>
              <MenuItem value="Staff">{roleLabel.Staff}</MenuItem>
              <MenuItem value="Admin">{roleLabel.Admin}</MenuItem>
            </TextField>
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => onClose(false)}>إلغاء</Button>
          <Button type="submit" variant="contained" disabled={saving}>{saving ? 'عم نحفظ…' : 'حفظ'}</Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}

/** New password for a user (admin). */
export function PasswordDialog({ user, onClose }: { user: UserRow | null; onClose: (saved: boolean) => void }) {
  const [password, setPassword] = useState('');
  const [confirm, setConfirm] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    setPassword('');
    setConfirm('');
    setError(null);
  }, [user]);

  const problem = password.length > 0 && password.length < 6 ? '6 أحرف على الأقل' : confirm && confirm !== password ? 'كلمتين السر مش متطابقين.' : null;

  async function save(event: FormEvent) {
    event.preventDefault();
    if (!user || problem || password.length < 6 || confirm !== password) return;
    setSaving(true);
    setError(null);
    try {
      await api('POST', `/users/${user.id}/reset-password`, { password });
      onClose(true);
    } catch (e) {
      setError(`ما قدرنا نحفظ: ${(e as Error).message}`);
    } finally {
      setSaving(false);
    }
  }

  return (
    <Dialog open={user !== null} onClose={() => onClose(false)} fullWidth maxWidth="xs">
      <form onSubmit={save} noValidate autoComplete="off">
        <DialogTitle>تغيير كلمة السر</DialogTitle>
        <DialogContent>
          <Stack spacing={1.5} sx={{ pt: 1 }}>
            <Typography>{`كلمة سر جديدة لـ ${user?.fullName ?? ''}`} (<span dir="ltr">{user?.userName}</span>)</Typography>
            {error && <Alert severity="error">{error}</Alert>}
            <TextField label="كلمة السر الجديدة" type="password" value={password} onChange={(e) => setPassword(e.target.value)} autoFocus required
              slotProps={{ htmlInput: { autoComplete: 'new-password' } }} />
            <TextField label="أعد كلمة السر" type="password" value={confirm} onChange={(e) => setConfirm(e.target.value)} required
              error={!!problem} helperText={problem ?? ' '} slotProps={{ htmlInput: { autoComplete: 'new-password' } }} />
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => onClose(false)}>إلغاء</Button>
          <Button type="submit" variant="contained" disabled={saving || !!problem || password.length < 6 || confirm !== password}>غيّر كلمة السر</Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
