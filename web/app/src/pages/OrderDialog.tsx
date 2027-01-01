import {
  Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, Grid, InputAdornment, MenuItem, Stack, TextField,
  useMediaQuery, useTheme,
} from '@mui/material';
import { useEffect, useRef, useState } from 'react';
import { api } from '../api/client';
import type { Area, Driver, Order, OrderStatus } from '../api/types';
import { parseNumber } from '../format';
import { newRequestKey, statusLabel, statuses } from '../orders';

const LAST_DRIVER_KEY = 'dt.lastDriverId';

export function lastDriverId(): number | null {
  try {
    const value = Number(localStorage.getItem(LAST_DRIVER_KEY));
    return value > 0 ? value : null;
  } catch {
    return null;
  }
}

function rememberDriver(id: number) {
  try {
    localStorage.setItem(LAST_DRIVER_KEY, String(id));
  } catch {
    // private mode: nothing to remember
  }
}

interface Props {
  open: boolean;
  order: Order | null; // null = new order
  day: string;
  areas: Area[];
  drivers: Driver[];
  currencySymbol: string;
  onClose: (changed: boolean) => void;
}

/**
 * Add or edit an order. New orders: "save and add the next one" keeps the dialog open, with the same day and driver.
 * Edits send the version that was loaded: if someone else changed the order meanwhile, the server refuses (409).
 */
export function OrderDialog({ open, order, day, areas, drivers, currencySymbol, onClose }: Props) {
  const theme = useTheme();
  const phone = useMediaQuery(theme.breakpoints.down('sm'));
  const [form, setForm] = useState(empty(day, null));
  const [touched, setTouched] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [savedCount, setSavedCount] = useState(0);
  const requestKey = useRef(newRequestKey());
  const phoneInput = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (!open) return;
    setForm(order ? fromOrder(order) : empty(day, lastDriverId()));
    setTouched(false);
    setError(null);
    setSavedCount(0);
    requestKey.current = newRequestKey();
  }, [open, order, day]);

  const amount = parseNumber(form.amount);
  const errors = {
    phone: form.customerPhone.replace(/\D/g, '').length < 6 ? 'رقم الهاتف مطلوب (6 أرقام على الأقل)' : null,
    area: form.areaId === '' ? 'اختار المنطقة' : null,
    driver: form.driverId === '' ? 'اختار الدرايفر' : null,
    amount: form.amount.trim() === '' ? 'حط المبلغ' : amount === null ? 'رقم مش صحيح' : amount < 0 ? 'المبلغ ما بيصير بالسالب' : null,
  };
  const valid = Object.values(errors).every((e) => e === null);

  const activeAreas = areas.filter((a) => a.isActive || a.id === order?.areaId);
  const activeDrivers = drivers.filter((d) => d.isActive || d.id === order?.driverId);

  async function save(event: { preventDefault(): void }, addAnother: boolean) {
    event.preventDefault();
    setTouched(true);
    if (!valid) return;
    setSaving(true);
    setError(null);
    const body = {
      orderDate: form.orderDate,
      reference: form.reference.trim() || null,
      customerName: form.customerName.trim() || null,
      customerPhone: form.customerPhone.trim(),
      areaId: Number(form.areaId),
      address: form.address.trim() || null,
      amount,
      driverId: Number(form.driverId),
      notes: form.notes.trim() || null,
      status: form.status,
      version: order?.version ?? 0,
    };
    try {
      if (order) {
        await api('PUT', `/orders/${order.id}`, body);
        onClose(true);
        return;
      }
      await api('POST', '/orders', body, { idempotencyKey: requestKey.current });
      requestKey.current = newRequestKey(); // the next order is a new request
      rememberDriver(body.driverId);
      if (addAnother) {
        setSavedCount((n) => n + 1);
        setForm({ ...empty(form.orderDate, body.driverId), areaId: form.areaId });
        setTouched(false);
        phoneInput.current?.focus();
      } else {
        onClose(true);
      }
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setSaving(false);
    }
  }

  const set = (key: keyof typeof form) => (e: { target: { value: string } }) => setForm({ ...form, [key]: e.target.value });
  const show = (message: string | null) => (touched ? message ?? ' ' : ' ');

  return (
    <Dialog open={open} onClose={() => onClose(savedCount > 0)} fullWidth maxWidth="md" fullScreen={phone}>
      <form onSubmit={(e) => void save(e, !order)} noValidate>
        <DialogTitle>{order ? 'تعديل طلبية' : 'طلبية جديدة'}</DialogTitle>
        <DialogContent>
          <Stack spacing={1} sx={{ pt: 1 }}>
            {error && <Alert severity="error">{`ما قدرنا نحفظ: ${error}`}</Alert>}
            {savedCount > 0 && <Alert severity="success">{`انحفظت (${savedCount}). زيد اللي بعدها`}</Alert>}
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField label="هاتف الزبون" value={form.customerPhone} onChange={set('customerPhone')} required fullWidth
                  autoFocus inputRef={phoneInput} error={touched && !!errors.phone} helperText={show(errors.phone)}
                  slotProps={{ htmlInput: { inputMode: 'tel', dir: 'ltr', maxLength: 30 } }} />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField label="اسم الزبون" value={form.customerName} onChange={set('customerName')} fullWidth helperText=" "
                  slotProps={{ htmlInput: { maxLength: 100 } }} />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField select label="المنطقة" value={form.areaId} onChange={set('areaId')} required fullWidth
                  error={touched && !!errors.area} helperText={show(errors.area)}>
                  {activeAreas.map((a) => <MenuItem key={a.id} value={String(a.id)}>{a.name}{a.isActive ? '' : ' (موقوفة)'}</MenuItem>)}
                </TextField>
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField label="العنوان" value={form.address} onChange={set('address')} fullWidth helperText=" "
                  slotProps={{ htmlInput: { maxLength: 250 } }} />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField label="المبلغ اللي بينقبض" value={form.amount} onChange={set('amount')} required fullWidth
                  error={touched && !!errors.amount} helperText={show(errors.amount)}
                  slotProps={{
                    htmlInput: { inputMode: 'decimal', dir: 'ltr' },
                    input: { endAdornment: <InputAdornment position="end">{currencySymbol}</InputAdornment> },
                  }} />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField select label="الدرايفر" value={form.driverId} onChange={set('driverId')} required fullWidth
                  error={touched && !!errors.driver} helperText={show(errors.driver)}>
                  {activeDrivers.map((d) => <MenuItem key={d.id} value={String(d.id)}>{d.name}{d.isActive ? '' : ' (موقوف)'}</MenuItem>)}
                </TextField>
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField label="رقم الطلبية / المرجع" value={form.reference} onChange={set('reference')} fullWidth helperText=" "
                  slotProps={{ htmlInput: { dir: 'ltr', maxLength: 50 } }} />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField label="اليوم" type="date" value={form.orderDate} onChange={set('orderDate')} required fullWidth helperText=" "
                  slotProps={{ inputLabel: { shrink: true } }} />
              </Grid>
              {order && (
                <Grid size={{ xs: 12, sm: 6 }}>
                  <TextField select label="الحالة" value={form.status} onChange={set('status')} fullWidth helperText=" ">
                    {statuses.map((s) => <MenuItem key={s} value={s}>{statusLabel[s]}</MenuItem>)}
                  </TextField>
                </Grid>
              )}
              <Grid size={12}>
                <TextField label="ملاحظات" value={form.notes} onChange={set('notes')} fullWidth multiline minRows={2}
                  slotProps={{ htmlInput: { maxLength: 250 } }} />
              </Grid>
            </Grid>
          </Stack>
        </DialogContent>
        <DialogActions sx={{ flexWrap: 'wrap', gap: 1 }}>
          <Button onClick={() => onClose(savedCount > 0)}>{savedCount > 0 ? 'سكّر' : 'إلغاء'}</Button>
          {!order && (
            <Button variant="outlined" disabled={saving} onClick={(e) => void save(e, false)}>
              حفظ وسكّر
            </Button>
          )}
          <Button type="submit" variant="contained" disabled={saving}>
            {saving ? 'عم نحفظ…' : order ? 'حفظ' : 'حفظ وزيد التانية'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}

function empty(day: string, driverId: number | null) {
  return {
    orderDate: day, reference: '', customerName: '', customerPhone: '', areaId: '', address: '', amount: '',
    driverId: driverId ? String(driverId) : '', notes: '', status: 'Assigned' as OrderStatus,
  };
}

function fromOrder(o: Order) {
  return {
    orderDate: o.orderDate, reference: o.reference ?? '', customerName: o.customerName ?? '', customerPhone: o.customerPhone,
    areaId: String(o.areaId), address: o.address ?? '', amount: String(o.amount), driverId: String(o.driverId),
    notes: o.notes ?? '', status: o.status,
  };
}
