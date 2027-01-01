import OpenInNewIcon from '@mui/icons-material/OpenInNew';
import SearchIcon from '@mui/icons-material/Search';
import {
  Alert, Card, CardActionArea, CardContent, Chip, Grid, InputAdornment, LinearProgress, MenuItem, Paper, Stack, Table, TableBody,
  TableCell, TableContainer, TableHead, TableRow, TextField, Typography, useMediaQuery, useTheme,
} from '@mui/material';
import { useEffect, useRef, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router';
import { api } from '../api/client';
import type { Area, Driver, Me, Order, OrderStatus, SearchResult } from '../api/types';
import { Empty, LoadError, PageHeader } from '../components/PageState';
import { useLoad } from '../components/useLoad';
import { money } from '../format';
import { statusColor, statusLabel, statuses } from '../orders';

const fields = ['text', 'area', 'driver', 'status', 'from', 'to'] as const;

/** Search all days. The criteria live in the address, so Back returns to the same results. */
export function SearchPage({ me }: { me: Me }) {
  const theme = useTheme();
  const wide = useMediaQuery(theme.breakpoints.up('md'));
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const [typed, setTyped] = useState(params.get('text') ?? '');
  const [result, setResult] = useState<SearchResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [searching, setSearching] = useState(false);
  const latest = useRef(0);
  const settings = me.settings;
  const lists = useLoad(() => Promise.all([api<Driver[]>('GET', '/drivers'), api<Area[]>('GET', '/areas')]));
  const drivers = lists.data?.[0] ?? [];
  const areas = lists.data?.[1] ?? [];

  const get = (key: (typeof fields)[number]) => params.get(key) ?? '';
  const set = (key: (typeof fields)[number], value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value);
    else next.delete(key);
    setParams(next, { replace: true });
  };

  // Typing waits a moment before searching
  useEffect(() => {
    const timer = setTimeout(() => {
      if (typed.trim() !== get('text')) set('text', typed.trim());
    }, 400);
    return () => clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [typed]);

  const text = get('text');
  const digitsOnly = text !== '' && /^[\d\s+\-()]+$/.test(text);
  const tooShort = digitsOnly && text.replace(/\D/g, '').length < 3;
  const empty = fields.every((f) => !get(f));
  const query = new URLSearchParams(fields.flatMap((f) => (get(f) ? [[f === 'area' ? 'areaId' : f === 'driver' ? 'driverId' : f, get(f)]] : []))).toString();

  useEffect(() => {
    if (empty || tooShort) {
      setResult(null);
      setError(null);
      return;
    }
    const id = ++latest.current;
    setSearching(true);
    api<SearchResult>('GET', `/orders/search?${query}`)
      .then((r) => {
        if (id === latest.current) { setResult(r); setError(null); } // an older search that ends late never replaces a newer one
      })
      .catch((e: Error) => {
        if (id === latest.current) setError(`صار خطأ بالبحث: ${e.message}`);
      })
      .finally(() => {
        if (id === latest.current) setSearching(false);
      });
  }, [query, empty, tooShort]);

  /** Opens the order's day on the orders page, filtered on the customer's phone. */
  const open = (o: Order) => navigate(`/orders?date=${o.orderDate}&q=${encodeURIComponent(o.customerPhone)}`);

  return (
    <>
      <PageHeader title="بحث سريع" />
      <Paper sx={{ p: 2, mb: 2 }}>
        <Grid container spacing={1.5}>
          <Grid size={12}>
            <TextField fullWidth autoFocus placeholder="رقم هاتف (أو جزء منه)، اسم زبون، أو رقم طلبية" value={typed}
              onChange={(e) => setTyped(e.target.value)}
              slotProps={{ htmlInput: { 'aria-label': 'بحث' }, input: { startAdornment: <InputAdornment position="start"><SearchIcon /></InputAdornment> } }} />
          </Grid>
          <Grid size={{ xs: 6, md: 3 }}>
            <TextField size="small" select fullWidth label="المنطقة" value={get('area')} onChange={(e) => set('area', e.target.value)}>
              <MenuItem value="">كل المناطق</MenuItem>
              {areas.map((a) => <MenuItem key={a.id} value={String(a.id)}>{a.name}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 6, md: 3 }}>
            <TextField size="small" select fullWidth label="الدرايفر" value={get('driver')} onChange={(e) => set('driver', e.target.value)}>
              <MenuItem value="">كل الدرايفرية</MenuItem>
              {drivers.map((d) => <MenuItem key={d.id} value={String(d.id)}>{d.name}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, md: 2 }}>
            <TextField size="small" select fullWidth label="الحالة" value={get('status')} onChange={(e) => set('status', e.target.value as OrderStatus | '')}>
              <MenuItem value="">الكل</MenuItem>
              {statuses.map((s) => <MenuItem key={s} value={s}>{statusLabel[s]}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 6, md: 2 }}>
            <TextField size="small" type="date" fullWidth label="من" value={get('from')} onChange={(e) => set('from', e.target.value)}
              slotProps={{ inputLabel: { shrink: true } }} />
          </Grid>
          <Grid size={{ xs: 6, md: 2 }}>
            <TextField size="small" type="date" fullWidth label="لـ" value={get('to')} onChange={(e) => set('to', e.target.value)}
              slotProps={{ inputLabel: { shrink: true } }} />
          </Grid>
        </Grid>
      </Paper>

      {searching && <LinearProgress sx={{ mb: 1 }} aria-label="عم نفتّش" />}
      {lists.error && <LoadError message={`ما قدرنا نحمّل القوائم: ${lists.error}`} onRetry={lists.reload} />}
      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
      {empty && <Empty>اكتب رقم هاتف أو اسم، أو اختار منطقة، والنتائج بتطلع من كل الأيام.</Empty>}
      {tooShort && <Empty>رقم الهاتف لازم يكون 3 أرقام على الأقل.</Empty>}
      {result && !empty && !tooShort && result.totalCount === 0 && <Empty>ما لقينا شي.</Empty>}

      {result && !empty && !tooShort && result.totalCount > 0 && (
        <>
          <Grid container spacing={1.5} sx={{ mb: 2 }}>
            {[
              { label: 'طلبيات', value: String(result.totalCount) },
              { label: statusLabel.Delivered, value: String(result.summary.delivered), color: 'success.main' },
              { label: statusLabel.Returned, value: String(result.summary.returned), color: 'error.main' },
              { label: 'المقبوض', value: money(result.summary.deliveredAmount, settings) },
            ].map((c) => (
              <Grid key={c.label} size={{ xs: 6, md: 3 }}>
                <Paper sx={{ p: 1.5, textAlign: 'center' }}>
                  <Typography variant="body2" color="text.secondary">{c.label}</Typography>
                  <Typography variant="h6" fontWeight={700} color={c.color}>{c.value}</Typography>
                </Paper>
              </Grid>
            ))}
          </Grid>
          {result.totalCount > result.items.length && (
            <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
              {`عم نعرض أحدث ${result.items.length} من ${result.totalCount}. المجاميع فوق على الكل. ضيّق البحث لتشوف الباقي.`}
            </Typography>
          )}
          <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
            <OpenInNewIcon fontSize="inherit" sx={{ verticalAlign: 'middle' }} /> كبسة على طلبية بتفتح يومها بصفحة الطلبيات.
          </Typography>

          {wide ? (
            <TableContainer component={Paper}>
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell>اليوم</TableCell>
                    <TableCell>الزبون</TableCell>
                    <TableCell>المنطقة</TableCell>
                    <TableCell>المبلغ</TableCell>
                    <TableCell>الدرايفر</TableCell>
                    <TableCell>الحالة</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {result.items.map((o) => (
                    <TableRow key={o.id} hover onClick={() => open(o)} sx={{ cursor: 'pointer' }}>
                      <TableCell sx={{ whiteSpace: 'nowrap' }}><span dir="ltr">{o.orderDate}</span></TableCell>
                      <TableCell>
                        <Typography fontWeight={600}>{o.customerName || '—'}</Typography>
                        <Typography variant="body2" color="text.secondary"><span dir="ltr">{o.customerPhone}</span>{o.reference && <> · #{o.reference}</>}</Typography>
                      </TableCell>
                      <TableCell>{o.areaName}</TableCell>
                      <TableCell sx={{ whiteSpace: 'nowrap' }}>{money(o.amount, settings)}</TableCell>
                      <TableCell>{o.driverName}</TableCell>
                      <TableCell><Chip size="small" color={statusColor[o.status]} label={statusLabel[o.status]} /></TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </TableContainer>
          ) : (
            <Stack spacing={1}>
              {result.items.map((o) => (
                <Card key={o.id} variant="outlined">
                  <CardActionArea onClick={() => open(o)}>
                    <CardContent>
                      <Stack direction="row" justifyContent="space-between">
                        <Typography fontWeight={700}>{o.customerName || '—'}</Typography>
                        <Typography fontWeight={700}>{money(o.amount, settings)}</Typography>
                      </Stack>
                      <Typography variant="body2" color="text.secondary"><span dir="ltr">{o.customerPhone}</span> · <span dir="ltr">{o.orderDate}</span></Typography>
                      <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mt: 0.5 }}>
                        <Typography variant="body2">{o.areaName} · {o.driverName}</Typography>
                        <Chip size="small" color={statusColor[o.status]} label={statusLabel[o.status]} />
                      </Stack>
                    </CardContent>
                  </CardActionArea>
                </Card>
              ))}
            </Stack>
          )}
        </>
      )}
    </>
  );
}
