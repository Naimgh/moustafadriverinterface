import {
  Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, InputAdornment, Stack, Table, TableBody, TableCell, TableRow, TextField,
} from '@mui/material';
import { useEffect, useState, type FormEvent } from 'react';
import { api } from '../api/client';
import type { Settings, SettlementRow } from '../api/types';
import { money, parseNumber } from '../format';
import { difference } from '../settlement';

interface Props {
  open: boolean;
  row: SettlementRow | null;
  day: string;
  settings: Settings;
  onClose: (saved: boolean) => void;
}

/** Close a driver's day (admin): what he handed in; any shortage or excess is carried to his next settlement. */
export function SettleDialog({ open, row, day, settings, onClose }: Props) {
  const [received, setReceived] = useState('');
  const [notes, setNotes] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    if (!open || !row) return;
    setReceived(String(row.due));
    setNotes('');
    setError(null);
  }, [open, row]);

  if (!row) return null;
  const amount = parseNumber(received);
  const diff = difference(row.due, amount);
  const invalid = amount === null || amount < 0;

  async function save(event: FormEvent) {
    event.preventDefault();
    if (!row || invalid) return;
    setSaving(true);
    setError(null);
    try {
      await api('POST', '/settlements', { driverId: row.driverId, day, amountReceived: amount, notes: notes.trim() || null });
      onClose(true);
    } catch (e) {
      setError(`ما قدرنا نسكّر: ${(e as Error).message}`);
    } finally {
      setSaving(false);
    }
  }

  const line = (label: string, value: string, strong = false) => (
    <TableRow>
      <TableCell sx={{ border: 0, py: 0.5, fontWeight: strong ? 700 : 400 }}>{label}</TableCell>
      <TableCell sx={{ border: 0, py: 0.5, fontWeight: strong ? 700 : 400 }} align="right">{value}</TableCell>
    </TableRow>
  );

  return (
    <Dialog open={open} onClose={() => onClose(false)} fullWidth maxWidth="xs">
      <form onSubmit={save} noValidate>
        <DialogTitle>{`تسكير ${row.driverName}`}</DialogTitle>
        <DialogContent>
          <Stack spacing={2}>
            {error && <Alert severity="error">{error}</Alert>}
            <Table size="small">
              <TableBody>
                {line('وصلت', `${row.summary.delivered} (رجعت ${row.summary.returned})`)}
                {line('المقبوض', money(row.summary.deliveredAmount, settings))}
                {line('عمولته', money(row.summary.deliveredCommission, settings))}
                {line('صافي اليوم', money(row.dayNet, settings))}
                {row.carried !== 0 && line(row.carried > 0 ? 'عليه من قبل' : 'إلو من قبل', money(Math.abs(row.carried), settings))}
                {line('المطلوب منه', money(row.due, settings), true)}
              </TableBody>
            </Table>
            <TextField label="قديش سلّم فعلاً" value={received} onChange={(e) => setReceived(e.target.value)} required autoFocus
              error={invalid} helperText={invalid ? 'حط مبلغ صحيح' : ' '}
              slotProps={{
                htmlInput: { inputMode: 'decimal', dir: 'ltr' },
                input: { endAdornment: <InputAdornment position="end">{settings.currencySymbol}</InputAdornment> },
              }} />
            {diff !== null && !invalid && (
              diff === 0
                ? <Alert severity="success">مظبوط، ما في فرق.</Alert>
                : diff > 0
                  ? <Alert severity="warning">{`ناقص ${money(diff, settings)}: بيندوّر عليه للتسكير الجاي.`}</Alert>
                  : <Alert severity="info">{`زيادة ${money(-diff, settings)}: بتندوّر إلو للتسكير الجاي.`}</Alert>
            )}
            <TextField label="ملاحظات (اختياري)" value={notes} onChange={(e) => setNotes(e.target.value)} multiline minRows={2}
              slotProps={{ htmlInput: { maxLength: 250 } }} />
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => onClose(false)}>إلغاء</Button>
          <Button type="submit" variant="contained" disabled={invalid || saving}>{saving ? 'عم نسكّر…' : 'سكّر'}</Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
