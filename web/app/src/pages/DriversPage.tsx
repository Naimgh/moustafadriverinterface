import AddIcon from '@mui/icons-material/Add';
import DeleteIcon from '@mui/icons-material/Delete';
import EditIcon from '@mui/icons-material/Edit';
import {
  Button, Card, CardActions, CardContent, Chip, FormControlLabel, IconButton, InputAdornment, Paper, Stack, Switch, Table,
  TableBody, TableCell, TableContainer, TableHead, TableRow, TextField, Tooltip, Typography, useMediaQuery, useTheme,
} from '@mui/material';
import SearchIcon from '@mui/icons-material/Search';
import { useMemo, useState } from 'react';
import { api } from '../api/client';
import type { Driver, Me } from '../api/types';
import { useConfirm } from '../components/ConfirmDialog';
import { useNotify } from '../components/Notify';
import { Empty, Loading, LoadError, PageHeader } from '../components/PageState';
import { useLoad } from '../components/useLoad';
import { money } from '../format';
import { DriverDialog } from './DriverDialog';

export function DriversPage({ me }: { me: Me }) {
  const theme = useTheme();
  const wide = useMediaQuery(theme.breakpoints.up('md'));
  const notify = useNotify();
  const confirm = useConfirm();
  const drivers = useLoad(() => api<Driver[]>('GET', '/drivers'));
  const [search, setSearch] = useState('');
  const [showInactive, setShowInactive] = useState(false);
  const [dialog, setDialog] = useState<{ open: boolean; driver: Driver | null }>({ open: false, driver: null });
  const settings = me.settings;

  const shown = useMemo(() => {
    const text = search.trim().toLowerCase();
    return (drivers.data ?? [])
      .filter((d) => showInactive || d.isActive)
      .filter((d) => !text || d.name.toLowerCase().includes(text) || d.phone.includes(text));
  }, [drivers.data, search, showInactive]);

  async function setActive(d: Driver, isActive: boolean) {
    try {
      await api('PATCH', `/drivers/${d.id}/active`, { isActive });
      notify(isActive ? `تفعّل ${d.name}` : `توقّف ${d.name}`);
      await drivers.reload();
    } catch (e) {
      notify(`ما زبط: ${(e as Error).message}`, 'error');
    }
  }

  async function remove(d: Driver) {
    const ok = await confirm({
      title: 'حذف درايفر',
      message: `أكيد بدك تحذف ${d.name}؟ ما فيك ترجّعه. إذا بس بدك توقّفه عن الشغل، استعمل زر الإيقاف.`,
      confirmText: 'حذف',
      danger: true,
    });
    if (!ok) return;
    try {
      await api('DELETE', `/drivers/${d.id}`);
      notify(`انحذف ${d.name}`);
      await drivers.reload();
    } catch (e) {
      notify(`ما قدرنا نحذف: ${(e as Error).message}`, 'error');
    }
  }

  const fee = (d: Driver) => (
    <>
      {money(d.commissionPerOrder ?? settings.defaultDeliveryFee, settings)}
      {d.commissionPerOrder != null && <Chip label="خاصة" size="small" color="secondary" variant="outlined" sx={{ ml: 1 }} />}
    </>
  );
  const status = (d: Driver) => <Chip size="small" label={d.isActive ? 'فعّال' : 'موقوف'} color={d.isActive ? 'success' : 'default'} />;
  const actions = (d: Driver) => (
    <>
      <Tooltip title={d.isActive ? 'إيقاف' : 'تفعيل'}>
        <Switch size="small" checked={d.isActive} onChange={(e) => void setActive(d, e.target.checked)}
          slotProps={{ input: { 'aria-label': `${d.isActive ? 'إيقاف' : 'تفعيل'} ${d.name}` } }} />
      </Tooltip>
      <Tooltip title="تعديل">
        <IconButton size="small" aria-label={`تعديل ${d.name}`} onClick={() => setDialog({ open: true, driver: d })}><EditIcon fontSize="small" /></IconButton>
      </Tooltip>
      <Tooltip title="حذف">
        <IconButton size="small" aria-label={`حذف ${d.name}`} onClick={() => void remove(d)}><DeleteIcon fontSize="small" /></IconButton>
      </Tooltip>
    </>
  );

  return (
    <>
      <PageHeader title="الدرايفرية" actions={
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setDialog({ open: true, driver: null })}>درايفر جديد</Button>
      } />

      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} alignItems={{ sm: 'center' }} sx={{ mb: 2 }}>
        <TextField size="small" placeholder="بحث بالاسم أو الرقم" value={search} onChange={(e) => setSearch(e.target.value)}
          sx={{ minWidth: 260 }}
          slotProps={{ htmlInput: { 'aria-label': 'بحث بالاسم أو الرقم' }, input: { startAdornment: <InputAdornment position="start"><SearchIcon /></InputAdornment> } }} />
        <FormControlLabel control={<Switch checked={showInactive} onChange={(e) => setShowInactive(e.target.checked)} />} label="إظهار الموقوفين" />
      </Stack>

      {drivers.loading && !drivers.data && <Loading />}
      {drivers.error && <LoadError message={`ما قدرنا نحمّل الدرايفرية: ${drivers.error}`} onRetry={drivers.reload} />}
      {drivers.data?.length === 0 && <Empty>لسا ما في درايفرية. كبّس «درايفر جديد» لتضيف أوّل واحد.</Empty>}
      {drivers.data && drivers.data.length > 0 && shown.length === 0 && <Empty>ما في نتائج للبحث.</Empty>}

      {shown.length > 0 && wide && (
        <TableContainer component={Paper}>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>الاسم</TableCell>
                <TableCell>الهاتف</TableCell>
                <TableCell>العمولة / طلبية</TableCell>
                <TableCell>الحالة</TableCell>
                <TableCell align="right" />
              </TableRow>
            </TableHead>
            <TableBody>
              {shown.map((d) => (
                <TableRow key={d.id} hover>
                  <TableCell>
                    <Typography fontWeight={600}>{d.name}</Typography>
                    {d.notes && <Typography variant="body2" color="text.secondary">{d.notes}</Typography>}
                  </TableCell>
                  <TableCell><span dir="ltr">{d.phone}</span></TableCell>
                  <TableCell>{fee(d)}</TableCell>
                  <TableCell>{status(d)}</TableCell>
                  <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>{actions(d)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}

      {shown.length > 0 && !wide && (
        <Stack spacing={1.5}>
          {shown.map((d) => (
            <Card key={d.id} variant="outlined">
              <CardContent sx={{ pb: 0 }}>
                <Stack direction="row" justifyContent="space-between" alignItems="center">
                  <Typography fontWeight={700}>{d.name}</Typography>
                  {status(d)}
                </Stack>
                <Typography color="text.secondary"><span dir="ltr">{d.phone}</span></Typography>
                <Typography variant="body2" component="div" sx={{ mt: 0.5 }}>العمولة: {fee(d)}</Typography>
                {d.notes && <Typography variant="body2" color="text.secondary">{d.notes}</Typography>}
              </CardContent>
              <CardActions sx={{ justifyContent: 'flex-end' }}>{actions(d)}</CardActions>
            </Card>
          ))}
        </Stack>
      )}

      <DriverDialog open={dialog.open} driver={dialog.driver} currencySymbol={settings.currencySymbol} defaultFee={settings.defaultDeliveryFee}
        onClose={() => setDialog({ open: false, driver: dialog.driver })}
        onSaved={() => {
          setDialog({ open: false, driver: dialog.driver });
          notify('انحفظ الدرايفر');
          void drivers.reload();
        }} />
    </>
  );
}
