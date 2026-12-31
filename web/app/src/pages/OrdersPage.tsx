import AddIcon from '@mui/icons-material/Add';
import ChevronLeftIcon from '@mui/icons-material/ChevronLeft';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import DeleteIcon from '@mui/icons-material/Delete';
import DoneIcon from '@mui/icons-material/Done';
import EditIcon from '@mui/icons-material/Edit';
import LockIcon from '@mui/icons-material/Lock';
import UndoIcon from '@mui/icons-material/Undo';
import KeyboardReturnIcon from '@mui/icons-material/KeyboardReturn';
import {
  Box, Button, Card, CardActions, CardContent, Chip, Grid, IconButton, MenuItem, Paper, Stack, Table, TableBody, TableCell,
  TableContainer, TableHead, TableRow, TextField, Tooltip, Typography, useMediaQuery, useTheme,
} from '@mui/material';
import { useMemo, useState } from 'react';
import { useSearchParams } from 'react-router';
import { api } from '../api/client';
import type { Area, Driver, Me, Order, OrderStatus, SettlementRow } from '../api/types';
import { useConfirm } from '../components/ConfirmDialog';
import { useNotify } from '../components/Notify';
import { Empty, Loading, LoadError, PageHeader } from '../components/PageState';
import { useLoad } from '../components/useLoad';
import { money } from '../format';
import { addDays, matchesText, statusColor, statusLabel, statuses, summarize } from '../orders';
import { OrderDialog } from './OrderDialog';

/** The day's orders: filters, totals, one-tap status, add/edit/delete. Closed (settled) driver days are locked. */
export function OrdersPage({ me }: { me: Me }) {
  const theme = useTheme();
  const wide = useMediaQuery(theme.breakpoints.up('md'));
  const notify = useNotify();
  const confirm = useConfirm();
  const [params, setParams] = useSearchParams();
  const day = params.get('date') ?? me.today;
  const text = params.get('q') ?? '';
  const driverFilter = params.get('driver') ?? '';
  const [areaFilter, setAreaFilter] = useState('');
  const [statusFilter, setStatusFilter] = useState<OrderStatus | ''>('');
  const [dialog, setDialog] = useState<{ open: boolean; order: Order | null }>({ open: false, order: null });
  const [busyId, setBusyId] = useState<number | null>(null);
  const settings = me.settings;

  const lists = useLoad(() => Promise.all([api<Driver[]>('GET', '/drivers'), api<Area[]>('GET', '/areas')]));
  const day$ = useLoad(
    () => Promise.all([
      api<Order[]>('GET', `/orders?date=${day}`),
      api<SettlementRow[]>('GET', `/settlements?date=${day}`),
    ]),
    [day],
  );
  const orders = day$.data?.[0] ?? [];
  const locked = useMemo(() => new Set((day$.data?.[1] ?? []).filter((r) => r.isSettled).map((r) => r.driverId)), [day$.data]);
  const drivers = lists.data?.[0] ?? [];
  const areas = lists.data?.[1] ?? [];

  const setParam = (key: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value);
    else next.delete(key);
    setParams(next, { replace: true });
  };

  const shown = orders
    .filter((o) => !driverFilter || String(o.driverId) === driverFilter)
    .filter((o) => !areaFilter || String(o.areaId) === areaFilter)
    .filter((o) => !statusFilter || o.status === statusFilter)
    .filter((o) => matchesText(o, text));
  const summary = summarize(shown);
  const filtered = shown.length !== orders.length;

  async function setStatus(o: Order, status: OrderStatus) {
    setBusyId(o.id);
    try {
      await api('PATCH', `/orders/${o.id}/status`, { status, version: o.version });
      await day$.reload();
    } catch (e) {
      notify(`ما زبط: ${(e as Error).message}`, 'error');
      await day$.reload();
    } finally {
      setBusyId(null);
    }
  }

  async function remove(o: Order) {
    const ok = await confirm({ title: 'حذف طلبية', message: `أكيد بدك تحذف طلبية ${o.customerPhone}؟ ما فيك ترجّعها.`, confirmText: 'حذف', danger: true });
    if (!ok) return;
    try {
      await api('DELETE', `/orders/${o.id}`);
      notify('انحذفت الطلبية');
      await day$.reload();
    } catch (e) {
      notify(`ما قدرنا نحذف: ${(e as Error).message}`, 'error');
    }
  }

  const statusButtons = (o: Order) => {
    const isLocked = locked.has(o.driverId);
    if (isLocked) return <Chip size="small" icon={<LockIcon />} label="مسكّرة" />;
    const busy = busyId === o.id;
    return o.status === 'Assigned' ? (
      <Stack direction="row" spacing={0.5}>
        <Button size="small" variant="contained" color="success" startIcon={<DoneIcon />} disabled={busy} onClick={() => void setStatus(o, 'Delivered')}>وصلت</Button>
        <Button size="small" variant="outlined" color="error" startIcon={<KeyboardReturnIcon />} disabled={busy} onClick={() => void setStatus(o, 'Returned')}>رجعت</Button>
      </Stack>
    ) : (
      <Tooltip title="رجّعها قيد التوصيل">
        <span>
          <IconButton size="small" aria-label="تراجع" disabled={busy} onClick={() => void setStatus(o, 'Assigned')}><UndoIcon fontSize="small" /></IconButton>
        </span>
      </Tooltip>
    );
  };

  const rowActions = (o: Order) => {
    const isLocked = locked.has(o.driverId);
    return (
      <>
        <Tooltip title="تعديل">
          <span>
            <IconButton size="small" aria-label={`تعديل طلبية ${o.customerPhone}`} disabled={isLocked} onClick={() => setDialog({ open: true, order: o })}>
              <EditIcon fontSize="small" />
            </IconButton>
          </span>
        </Tooltip>
        <Tooltip title="حذف">
          <span>
            <IconButton size="small" aria-label={`حذف طلبية ${o.customerPhone}`} disabled={isLocked} onClick={() => void remove(o)}>
              <DeleteIcon fontSize="small" />
            </IconButton>
          </span>
        </Tooltip>
      </>
    );
  };

  const statusChip = (o: Order) => <Chip size="small" color={statusColor[o.status]} label={statusLabel[o.status]} />;

  return (
    <>
      <PageHeader title="الطلبيات" actions={
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setDialog({ open: true, order: null })}
          disabled={!lists.data || drivers.filter((d) => d.isActive).length === 0}>
          طلبية جديدة
        </Button>
      } />

      {/* Day */}
      <Stack direction="row" alignItems="center" spacing={1} sx={{ mb: 2 }} flexWrap="wrap" useFlexGap>
        <IconButton aria-label="اليوم اللي قبل" onClick={() => setParam('date', addDays(day, -1))}><ChevronRightIcon /></IconButton>
        <TextField size="small" type="date" label="اليوم" value={day} onChange={(e) => setParam('date', e.target.value)}
          slotProps={{ inputLabel: { shrink: true } }} />
        <IconButton aria-label="اليوم اللي بعد" onClick={() => setParam('date', addDays(day, 1))}><ChevronLeftIcon /></IconButton>
        {day !== me.today && <Button size="small" onClick={() => setParam('date', '')}>اليوم</Button>}
      </Stack>

      {/* Filters */}
      <Grid container spacing={1.5} sx={{ mb: 2 }}>
        <Grid size={{ xs: 12, md: 3 }}>
          <TextField size="small" fullWidth placeholder="هاتف، اسم أو رقم طلبية" value={text} onChange={(e) => setParam('q', e.target.value)}
            slotProps={{ htmlInput: { 'aria-label': 'فلترة' } }} />
        </Grid>
        <Grid size={{ xs: 4, md: 3 }}>
          <TextField size="small" select fullWidth label="الدرايفر" value={driverFilter} onChange={(e) => setParam('driver', e.target.value)}>
            <MenuItem value="">الكل</MenuItem>
            {drivers.map((d) => <MenuItem key={d.id} value={String(d.id)}>{d.name}</MenuItem>)}
          </TextField>
        </Grid>
        <Grid size={{ xs: 4, md: 3 }}>
          <TextField size="small" select fullWidth label="المنطقة" value={areaFilter} onChange={(e) => setAreaFilter(e.target.value)}>
            <MenuItem value="">الكل</MenuItem>
            {areas.map((a) => <MenuItem key={a.id} value={String(a.id)}>{a.name}</MenuItem>)}
          </TextField>
        </Grid>
        <Grid size={{ xs: 4, md: 3 }}>
          <TextField size="small" select fullWidth label="الحالة" value={statusFilter} onChange={(e) => setStatusFilter(e.target.value as OrderStatus | '')}>
            <MenuItem value="">الكل</MenuItem>
            {statuses.map((s) => <MenuItem key={s} value={s}>{statusLabel[s]}</MenuItem>)}
          </TextField>
        </Grid>
      </Grid>

      {/* Totals */}
      <Grid container spacing={1.5} sx={{ mb: 2 }}>
        {[
          { label: filtered ? 'طلبيات (بالفلتر)' : 'طلبيات', value: String(summary.total) },
          { label: statusLabel.Assigned, value: String(summary.assigned), color: 'warning.main' },
          { label: statusLabel.Delivered, value: String(summary.delivered), color: 'success.main' },
          { label: statusLabel.Returned, value: String(summary.returned), color: 'error.main' },
          { label: 'المقبوض', value: money(summary.deliveredAmount, settings) },
          { label: 'الصافي بعد العمولة', value: money(summary.net, settings) },
        ].map((card) => (
          <Grid key={card.label} size={{ xs: 6, sm: 4, md: 2 }}>
            <Paper sx={{ p: 1.5, textAlign: 'center' }}>
              <Typography variant="body2" color="text.secondary">{card.label}</Typography>
              <Typography variant="h6" fontWeight={700} color={card.color}>{card.value}</Typography>
            </Paper>
          </Grid>
        ))}
      </Grid>

      {locked.size > 0 && (
        <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
          <LockIcon fontSize="inherit" sx={{ verticalAlign: 'middle' }} /> الدرايفرية المسكّرين باليوم المختار: طلبياتهم مقفولة.
        </Typography>
      )}

      {(day$.loading && !day$.data) || (lists.loading && !lists.data) ? <Loading /> : null}
      {day$.error && <LoadError message={`ما قدرنا نحمّل الطلبيات: ${day$.error}`} onRetry={day$.reload} />}
      {lists.error && <LoadError message={`ما قدرنا نحمّل البيانات: ${lists.error}`} onRetry={lists.reload} />}
      {day$.data && orders.length === 0 && <Empty>ما في طلبيات بهاليوم.</Empty>}
      {day$.data && orders.length > 0 && shown.length === 0 && <Empty>ما في طلبيات بتطابق الفلاتر.</Empty>}

      {shown.length > 0 && wide && (
        <TableContainer component={Paper}>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>الزبون</TableCell>
                <TableCell>المنطقة</TableCell>
                <TableCell>المبلغ</TableCell>
                <TableCell>الدرايفر</TableCell>
                <TableCell>الحالة</TableCell>
                <TableCell />
                <TableCell align="right" />
              </TableRow>
            </TableHead>
            <TableBody>
              {shown.map((o) => (
                <TableRow key={o.id} hover>
                  <TableCell>
                    <Typography fontWeight={600}>{o.customerName || '—'}</Typography>
                    <Typography variant="body2" color="text.secondary">
                      <span dir="ltr">{o.customerPhone}</span>{o.reference && <> · #{o.reference}</>}
                    </Typography>
                    {o.notes && <Typography variant="body2" color="text.secondary">{o.notes}</Typography>}
                  </TableCell>
                  <TableCell>
                    {o.areaName}
                    {o.address && <Typography variant="body2" color="text.secondary">{o.address}</Typography>}
                  </TableCell>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{money(o.amount, settings)}</TableCell>
                  <TableCell>{o.driverName}</TableCell>
                  <TableCell>{statusChip(o)}</TableCell>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{statusButtons(o)}</TableCell>
                  <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>{rowActions(o)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}

      {shown.length > 0 && !wide && (
        <Stack spacing={1.5}>
          {shown.map((o) => (
            <Card key={o.id} variant="outlined">
              <CardContent sx={{ pb: 0 }}>
                <Stack direction="row" justifyContent="space-between" alignItems="flex-start" spacing={1}>
                  <Box sx={{ minWidth: 0 }}>
                    <Typography fontWeight={700} noWrap>{o.customerName || '—'}</Typography>
                    <Typography variant="body2" color="text.secondary"><span dir="ltr">{o.customerPhone}</span>{o.reference && <> · #{o.reference}</>}</Typography>
                  </Box>
                  <Typography fontWeight={700} sx={{ whiteSpace: 'nowrap' }}>{money(o.amount, settings)}</Typography>
                </Stack>
                <Typography variant="body2" sx={{ mt: 0.5 }}>{o.areaName}{o.address && ` · ${o.address}`}</Typography>
                <Typography variant="body2" color="text.secondary">{o.driverName}</Typography>
                {o.notes && <Typography variant="body2" color="text.secondary">{o.notes}</Typography>}
              </CardContent>
              <CardActions sx={{ justifyContent: 'space-between' }}>
                <Stack direction="row" spacing={1} alignItems="center">{statusChip(o)}{statusButtons(o)}</Stack>
                <Box>{rowActions(o)}</Box>
              </CardActions>
            </Card>
          ))}
        </Stack>
      )}

      <OrderDialog open={dialog.open} order={dialog.order} day={day} areas={areas} drivers={drivers}
        currencySymbol={settings.currencySymbol}
        onClose={(changed) => {
          setDialog({ open: false, order: dialog.order });
          if (changed) {
            notify('انحفظت الطلبية');
            void day$.reload();
          }
        }} />
    </>
  );
}
