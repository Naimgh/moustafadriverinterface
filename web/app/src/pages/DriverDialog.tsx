import {
  Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, InputAdornment, Stack, Switch, TextField,
} from '@mui/material';
import { useEffect, useState, type FormEvent } from 'react';
import { api } from '../api/client';
import type { Driver } from '../api/types';
import { parseNumber } from '../format';

interface Props {
  open: boolean;
  driver: Driver | null; // null = new driver
  currencySymbol: string;
  defaultFee: number;
  onClose: () => void;
  onSaved: () => void;
}

/** Add or edit a driver. Works on a copy: nothing changes in the list until it is saved. */
export function DriverDialog({ open, driver, currencySymbol, defaultFee, onClose, onSaved }: Props) {
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [notes, setNotes] = useState('');
  const [ownFee, setOwnFee] = useState(false);
  const [fee, setFee] = useState('');
  const [isActive, setIsActive] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [touched, setTouched] = useState(false);

  useEffect(() => {
    if (!open) return;
    setName(driver?.name ?? '');
    setPhone(driver?.phone ?? '');
    setNotes(driver?.notes ?? '');
    setOwnFee(driver?.commissionPerOrder != null);
    setFee(driver?.commissionPerOrder != null ? String(driver.commissionPerOrder) : '');
    setIsActive(driver?.isActive ?? true);
    setError(null);
    setTouched(false);
  }, [open, driver]);

  const feeValue = parseNumber(fee);
  const errors = {
    name: name.trim() === '' ? 'الاسم مطلوب' : null,
    phone: phone.trim() === '' ? 'رقم الهاتف مطلوب' : null,
    fee: !ownFee ? null : fee.trim() === '' ? 'حط قيمة العمولة' : feeValue === null ? 'رقم مش صحيح' : feeValue < 0 ? 'العمولة ما بتصير تكون بالسالب.' : null,
  };
  const valid = !errors.name && !errors.phone && !errors.fee;

  async function save(event: FormEvent) {
    event.preventDefault();
    setTouched(true);
    if (!valid) return;
    setSaving(true);
    setError(null);
    const body = { name: name.trim(), phone: phone.trim(), notes: notes.trim() || null, commissionPerOrder: ownFee ? feeValue : null, isActive };
    try {
      if (driver) await api('PUT', `/drivers/${driver.id}`, body);
      else await api('POST', '/drivers', body);
      onSaved();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setSaving(false);
    }
  }

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <form onSubmit={save} noValidate>
        <DialogTitle>{driver ? 'تعديل درايفر' : 'درايفر جديد'}</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ pt: 1 }}>
            {error && <Alert severity="error">{`ما قدرنا نحفظ: ${error}`}</Alert>}
            <TextField label="الاسم" value={name} onChange={(e) => setName(e.target.value)} required autoFocus
              error={touched && !!errors.name} helperText={touched ? errors.name ?? ' ' : ' '} slotProps={{ htmlInput: { maxLength: 100 } }} />
            <TextField label="رقم الهاتف" value={phone} onChange={(e) => setPhone(e.target.value)} required
              error={touched && !!errors.phone} helperText={touched ? errors.phone ?? ' ' : ' '}
              slotProps={{ htmlInput: { inputMode: 'tel', dir: 'ltr', maxLength: 30 } }} />
            <FormControlLabel control={<Switch checked={ownFee} onChange={(e) => setOwnFee(e.target.checked)} />}
              label={`عمولة خاصة لهالدرايفر (الافتراضية ${defaultFee} ${currencySymbol})`} />
            {ownFee && (
              <TextField label="العمولة عن كل طلبية واصلة" value={fee} onChange={(e) => setFee(e.target.value)} required
                error={touched && !!errors.fee} helperText={touched ? errors.fee ?? ' ' : ' '}
                slotProps={{
                  htmlInput: { inputMode: 'decimal', dir: 'ltr' },
                  input: { endAdornment: <InputAdornment position="end">{currencySymbol}</InputAdornment> },
                }} />
            )}
            <TextField label="ملاحظات" value={notes} onChange={(e) => setNotes(e.target.value)} multiline minRows={2}
              slotProps={{ htmlInput: { maxLength: 250 } }} />
            <FormControlLabel control={<Switch checked={isActive} onChange={(e) => setIsActive(e.target.checked)} />}
              label={isActive ? 'فعّال' : 'موقوف'} />
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose}>إلغاء</Button>
          <Button type="submit" variant="contained" disabled={saving}>{saving ? 'عم نحفظ…' : 'حفظ'}</Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
