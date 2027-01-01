import ChevronLeftIcon from '@mui/icons-material/ChevronLeft';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import DownloadIcon from '@mui/icons-material/Download';
import LockIcon from '@mui/icons-material/Lock';
import LockOpenIcon from '@mui/icons-material/LockOpen';
import PrintIcon from '@mui/icons-material/Print';
import {
  Alert, Box, Button, Card, CardActions, CardContent, Chip, Grid, IconButton, Paper, Stack, Table, TableBody, TableCell,
  TableContainer, TableFooter, TableHead, TableRow, TextField, Typography, useMediaQuery, useTheme,
} from '@mui/material';
import { useState } from 'react';
import { useSearchParams } from 'react-router';
import { api } from '../api/client';
import type { Me, SettlementRow } from '../api/types';
import { useConfirm } from '../components/ConfirmDialog';
import { useNotify } from '../components/Notify';
import { Empty, Loading, LoadError, PageHeader } from '../components/PageState';
import { useLoad } from '../components/useLoad';
import { money } from '../format';
import { addDays } from '../orders';
import { totals } from '../settlement';
import { SettleDialog } from './SettleDialog';

/** Daily settlement per driver. Closing and reopening are for admins; anyone can view, print and download. */
export function SettlementsPage({ me }: { me: Me }) {
  const theme = useTheme();
  const wide = useMediaQuery(theme.breakpoints.up('md'));
  const notify = useNotify();
  const confirm = useConfirm();
  const [params, setParams] = useSearchParams();
  const day = params.get('date') ?? me.today;
  const settings = me.settings;
  const data = useLoad(() => api<SettlementRow[]>('GET', `/settlements?date=${day}`), [day]);
  const [closing, setClosing] = useState<SettlementRow | null>(null);
  const rows = data.data ?? [];
  const sum = totals(rows);

  const setDay = (value: string) => {
    const next = new URLSearchParams(params);
    if (value && value !== me.today) next.set('date', value);
    else next.delete('date');
    setParams(next, { replace: true });
  };

  async function reopen(row: SettlementRow) {
    const ok = await confirm({
      title: 'فتح التسكير',
      message: `أكيد بدك تفتح تسكير ${row.driverName}؟ المبلغ المسجّل بينمحى وطلبياته بهاليوم بيرجعوا ينفتحوا للتعديل. بعدين لازم تسكّره من جديد.`,
      confirmText: 'افتح',
      danger: true,
    });
    if (!ok) return;
    try {
      await api('DELETE', `/settlements/${row.driverId}/${day}`);
      notify(`انفتح تسكير ${row.driverName}`);
      await data.reload();
    } catch (e) {
      notify((e as Error).message, 'error');
    }
  }

  const carried = (r: SettlementRow) =>
    r.carried === 0 ? '—' : `${money(Math.abs(r.carried), settings)} ${r.carried > 0 ? 'عليه' : 'إلو'}`;

  const status = (r: SettlementRow) => {
    if (r.isSettled && r.settled) {
      const b = r.settled.balance;
      return (
        <Stack spacing={0.5} alignItems="flex-start">
          <Chip size="small" color="success" icon={<LockIcon />} label={`استلمنا ${money(r.settled.amountReceived, settings)}`} />
          {b !== 0 && <Typography variant="body2" color={b > 0 ? 'warning.main' : 'info.main'}>{`${b > 0 ? 'ناقص' : 'زيادة'} ${money(Math.abs(b), settings)}`}</Typography>}
          {r.settled.notes && <Typography variant="body2" color="text.secondary">{r.settled.notes}</Typography>}
        </Stack>
      );
    }
    if (r.hasOpenOrders) return <Chip size="small" color="warning" label="عنده طلبيات قيد التوصيل" />;
    return <Chip size="small" variant="outlined" label="مش مسكّر" />;
  };

  const actions = (r: SettlementRow) => {
    if (!me.isAdmin) return null;
    if (r.isSettled) {
      return r.canReopen ? (
        <Button size="small" startIcon={<LockOpenIcon />} onClick={() => void reopen(r)}>فتح التسكير</Button>
      ) : null;
    }
    return (
      <Button size="small" variant="contained" startIcon={<LockIcon />} disabled={r.hasOpenOrders} onClick={() => setClosing(r)}>
        تسكير
      </Button>
    );
  };

  return (
    <>
      <Box className="print-only" sx={{ mb: 2 }}>
        <Typography variant="h5" fontWeight={700}>{settings.companyName}</Typography>
        <Typography>{`التسكير اليومي · ${day}`}</Typography>
      </Box>

      <Box className="no-print">
        <PageHeader title="التسكير اليومي" actions={
          <>
            <Button startIcon={<PrintIcon />} onClick={() => window.print()} disabled={rows.length === 0}>طباعة</Button>
            <Button startIcon={<DownloadIcon />} href={`/api/v1/settlements/export?date=${day}`} disabled={rows.length === 0}>Excel</Button>
          </>
        } />
        <Stack direction="row" alignItems="center" spacing={1} sx={{ mb: 2 }} flexWrap="wrap" useFlexGap>
          <IconButton aria-label="اليوم اللي قبل" onClick={() => setDay(addDays(day, -1))}><ChevronRightIcon /></IconButton>
          <TextField size="small" type="date" label="اليوم" value={day} onChange={(e) => setDay(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
          <IconButton aria-label="اليوم اللي بعد" onClick={() => setDay(addDays(day, 1))}><ChevronLeftIcon /></IconButton>
          {day !== me.today && <Button size="small" onClick={() => setDay('')}>اليوم</Button>}
        </Stack>
        {!me.isAdmin && <Alert severity="info" sx={{ mb: 2 }}>التسكير والفتح للمدير بس.</Alert>}
      </Box>

      {data.loading && !data.data && <Loading />}
      {data.error && <LoadError message={`ما قدرنا نحسب التسكير: ${data.error}`} onRetry={data.reload} />}
      {data.data && rows.length === 0 && <Empty>ما في طلبيات ولا مبالغ مدوّرة بهاليوم.</Empty>}

      {rows.length > 0 && (
        <>
          <Grid container spacing={1.5} sx={{ mb: 2 }}>
            {[
              { label: 'المقبوض', value: money(sum.collected, settings) },
              { label: 'العمولات', value: money(sum.commission, settings) },
              { label: 'استلمنا', value: money(sum.received, settings) },
              { label: 'لسا مطلوب', value: money(sum.owed, settings), color: sum.owed > 0 ? 'warning.main' : undefined },
              { label: 'مسكّرين', value: `${sum.settled} / ${rows.length}` },
            ].map((c) => (
              <Grid key={c.label} size={{ xs: 6, sm: 4, md: 2.4 }}>
                <Paper sx={{ p: 1.5, textAlign: 'center' }}>
                  <Typography variant="body2" color="text.secondary">{c.label}</Typography>
                  <Typography variant="h6" fontWeight={700} color={c.color}>{c.value}</Typography>
                </Paper>
              </Grid>
            ))}
          </Grid>
          <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }} className="no-print">
            لسا مطلوب: المطلوب من غير المسكّرين + النواقص (أو الزوايد) من المسكّرين.
          </Typography>

          {wide || typeof window === 'undefined' ? (
            <TableContainer component={Paper}>
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell>الدرايفر</TableCell>
                    <TableCell>وصلت / رجعت</TableCell>
                    <TableCell>المقبوض</TableCell>
                    <TableCell>عمولته</TableCell>
                    <TableCell>صافي اليوم</TableCell>
                    <TableCell>المدوّر</TableCell>
                    <TableCell>المطلوب منه</TableCell>
                    <TableCell>التسكير</TableCell>
                    <TableCell className="no-print" />
                  </TableRow>
                </TableHead>
                <TableBody>
                  {rows.map((r) => (
                    <TableRow key={r.driverId}>
                      <TableCell>
                        <Typography fontWeight={600}>{r.driverName}</Typography>
                        <Typography variant="body2" color="text.secondary"><span dir="ltr">{r.driverPhone}</span></Typography>
                      </TableCell>
                      <TableCell>{`${r.summary.delivered} / ${r.summary.returned}`}</TableCell>
                      <TableCell sx={{ whiteSpace: 'nowrap' }}>{money(r.summary.deliveredAmount, settings)}</TableCell>
                      <TableCell sx={{ whiteSpace: 'nowrap' }}>{money(r.summary.deliveredCommission, settings)}</TableCell>
                      <TableCell sx={{ whiteSpace: 'nowrap' }}>{money(r.dayNet, settings)}</TableCell>
                      <TableCell sx={{ whiteSpace: 'nowrap' }}>{carried(r)}</TableCell>
                      <TableCell sx={{ whiteSpace: 'nowrap', fontWeight: 700 }}>{money(r.due, settings)}</TableCell>
                      <TableCell>{status(r)}</TableCell>
                      <TableCell className="no-print" align="right">{actions(r)}</TableCell>
                    </TableRow>
                  ))}
                </TableBody>
                <TableFooter>
                  <TableRow>
                    <TableCell sx={{ fontWeight: 700 }}>المجموع</TableCell>
                    <TableCell />
                    <TableCell sx={{ fontWeight: 700, whiteSpace: 'nowrap' }}>{money(sum.collected, settings)}</TableCell>
                    <TableCell sx={{ fontWeight: 700, whiteSpace: 'nowrap' }}>{money(sum.commission, settings)}</TableCell>
                    <TableCell colSpan={3} />
                    <TableCell sx={{ fontWeight: 700, whiteSpace: 'nowrap' }}>{`لسا مطلوب ${money(sum.owed, settings)}`}</TableCell>
                    <TableCell className="no-print" />
                  </TableRow>
                </TableFooter>
              </Table>
            </TableContainer>
          ) : (
            <Stack spacing={1.5}>
              {rows.map((r) => (
                <Card key={r.driverId} variant="outlined">
                  <CardContent sx={{ pb: 0 }}>
                    <Stack direction="row" justifyContent="space-between" alignItems="center">
                      <Typography fontWeight={700}>{r.driverName}</Typography>
                      <Typography fontWeight={700}>{money(r.due, settings)}</Typography>
                    </Stack>
                    <Typography variant="body2" color="text.secondary">
                      {`وصلت ${r.summary.delivered} · رجعت ${r.summary.returned} · المقبوض ${money(r.summary.deliveredAmount, settings)} · عمولته ${money(r.summary.deliveredCommission, settings)}`}
                    </Typography>
                    {r.carried !== 0 && <Typography variant="body2" color="text.secondary">{`المدوّر: ${carried(r)}`}</Typography>}
                    <Box sx={{ mt: 1 }}>{status(r)}</Box>
                  </CardContent>
                  <CardActions sx={{ justifyContent: 'flex-end' }} className="no-print">{actions(r)}</CardActions>
                </Card>
              ))}
            </Stack>
          )}
        </>
      )}

      <SettleDialog open={closing !== null} row={closing} day={day} settings={settings}
        onClose={(saved) => {
          const name = closing?.driverName;
          setClosing(null);
          if (saved) {
            notify(`تسكّر ${name}`);
            void data.reload();
          }
        }} />
    </>
  );
}
