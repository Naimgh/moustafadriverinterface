import { Alert, Button, Divider, InputAdornment, Paper, Stack, TextField, Typography } from '@mui/material';
import { useEffect, useState, type ChangeEvent, type FormEvent } from 'react';
import { api } from '../api/client';
import type { Settings } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { useNotify } from '../components/Notify';
import { Loading, LoadError, PageHeader } from '../components/PageState';
import { useLoad } from '../components/useLoad';
import { parseNumber } from '../format';
import { AreasManager } from './AreasManager';

export function SettingsPage() {
  const { reload: reloadMe } = useAuth();
  const notify = useNotify();
  const settings = useLoad(() => api<Settings>('GET', '/settings'));
  const [form, setForm] = useState({ companyName: '', currencyCode: '', currencySymbol: '', fee: '', timeZone: '' });
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    if (!settings.data) return;
    const s = settings.data;
    setForm({ companyName: s.companyName, currencyCode: s.currencyCode, currencySymbol: s.currencySymbol, fee: String(s.defaultDeliveryFee), timeZone: s.timeZone });
  }, [settings.data]);

  const fee = parseNumber(form.fee);
  const feeError = form.fee.trim() === '' ? 'مطلوبة' : fee === null ? 'رقم مش صحيح' : fee < 0 ? 'العمولة ما بتصير تكون بالسالب.' : null;
  const valid = form.companyName.trim() !== '' && form.currencyCode.trim() !== '' && form.currencySymbol.trim() !== '' && !feeError && form.timeZone.trim() !== '';

  async function save(event: FormEvent) {
    event.preventDefault();
    if (!valid) return;
    setError(null);
    setSaving(true);
    try {
      await api('PUT', '/settings', {
        companyName: form.companyName.trim(),
        currencyCode: form.currencyCode.trim(),
        currencySymbol: form.currencySymbol.trim(),
        defaultDeliveryFee: fee,
        timeZone: form.timeZone.trim(),
      });
      notify('انحفظت الإعدادات');
      await settings.reload();
      await reloadMe(); // company name in the top bar, currency, today's date
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setSaving(false);
    }
  }

  const set = (key: keyof typeof form) => (e: ChangeEvent<HTMLInputElement>) => setForm({ ...form, [key]: e.target.value });

  return (
    <Stack spacing={3}>
      <PageHeader title="الإعدادات" />
      {settings.loading && !settings.data && <Loading />}
      {settings.error && <LoadError message={`ما قدرنا نقرا الإعدادات: ${settings.error}`} onRetry={settings.reload} />}
      {settings.data && (
        <Paper sx={{ p: { xs: 2, md: 3 } }}>
          <form onSubmit={save} noValidate>
            <Stack spacing={2.5} sx={{ maxWidth: 560 }}>
              {error && <Alert severity="error">{`ما قدرنا نحفظ: ${error}`}</Alert>}
              <Typography variant="subtitle1" fontWeight={700}>عام</Typography>
              <TextField label="اسم الشركة" value={form.companyName} onChange={set('companyName')} required
                error={form.companyName.trim() === ''} helperText={form.companyName.trim() === '' ? 'اسم الشركة مطلوب' : ' '} />
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                <TextField label="رمز العملة" value={form.currencyCode} onChange={set('currencyCode')} required fullWidth
                  helperText="مثلاً USD أو LBP" slotProps={{ htmlInput: { dir: 'ltr' } }} />
                <TextField label="الرمز" value={form.currencySymbol} onChange={set('currencySymbol')} required fullWidth
                  helperText="مثلاً $ أو ل.ل" />
              </Stack>

              <Divider />
              <Typography variant="subtitle1" fontWeight={700}>عمولة الدرايفر</Typography>
              <TextField label="العمولة الافتراضية عن كل طلبية واصلة" value={form.fee} onChange={set('fee')} required
                error={!!feeError} helperText={feeError ?? 'الدرايفر اللي ما إلو عمولة خاصة بياخد هيدي.'}
                slotProps={{
                  htmlInput: { inputMode: 'decimal', dir: 'ltr' },
                  input: { endAdornment: <InputAdornment position="end">{form.currencySymbol}</InputAdornment> },
                }} />

              <Divider />
              <Typography variant="subtitle1" fontWeight={700}>الوقت</Typography>
              <TextField label="المنطقة الزمنية" value={form.timeZone} onChange={set('timeZone')} required
                helperText="مثلاً Asia/Beirut. منها بيتحدّد «اليوم» بالطلبيات والتسكير." slotProps={{ htmlInput: { dir: 'ltr' } }} />

              <Stack direction="row">
                <Button type="submit" variant="contained" disabled={!valid || saving}>
                  {saving ? 'عم نحفظ…' : 'حفظ'}
                </Button>
              </Stack>
            </Stack>
          </form>
        </Paper>
      )}
      <AreasManager />
    </Stack>
  );
}
