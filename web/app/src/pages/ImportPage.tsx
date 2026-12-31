import UploadFileIcon from '@mui/icons-material/UploadFile';
import {
  Alert, Box, Button, Checkbox, Chip, FormControlLabel, LinearProgress, MenuItem, Paper, Stack, Table, TableBody, TableCell,
  TableContainer, TableHead, TableRow, TextField, Typography,
} from '@mui/material';
import { useMemo, useRef, useState, type ChangeEvent } from 'react';
import { api, upload } from '../api/client';
import type { Area, Driver, ImportOutcome, Me, ParseResult } from '../api/types';
import { useNotify } from '../components/Notify';
import { LoadError, PageHeader } from '../components/PageState';
import { useLoad } from '../components/useLoad';
import { money } from '../format';
import { blockingReason, commitRows, initialChoices, NEW_AREA, normalize, planRows, type Choices } from '../importPlan';
import { newRequestKey } from '../orders';

/** Bolt Drop "Start Driver Delivery Task List" PDFs → orders, in four steps. */
export function ImportPage({ me }: { me: Me }) {
  const notify = useNotify();
  const settings = me.settings;
  const lists = useLoad(() => Promise.all([api<Driver[]>('GET', '/drivers'), api<Area[]>('GET', '/areas')]));
  const drivers = (lists.data?.[0] ?? []).filter((d) => d.isActive);
  const areas = (lists.data?.[1] ?? []).filter((a) => a.isActive);
  const fileInput = useRef<HTMLInputElement>(null);

  const [parsed, setParsed] = useState<ParseResult | null>(null);
  const [choices, setChoices] = useState<Choices | null>(null);
  const [remember, setRemember] = useState(true);
  const [results, setResults] = useState<Record<string, string | null>>({});
  const [busy, setBusy] = useState<'reading' | 'saving' | null>(null);
  const [error, setError] = useState<string | null>(null);
  const requestKey = useRef(newRequestKey());

  const rows = useMemo(() => (parsed ? planRows(parsed) : []), [parsed]);
  const driverKeys = useMemo(() => [...new Map(rows.map((r) => [normalize(r.row.driver), r.row.driver])).entries()], [rows]);
  const addressKeys = useMemo(() => [...new Map(rows.map((r) => [normalize(r.row.address), r.row.address])).entries()], [rows]);
  const reason = choices ? blockingReason(rows, choices) : null;
  const done = Object.keys(results).length > 0;

  async function choose(event: ChangeEvent<HTMLInputElement>) {
    const files = [...(event.target.files ?? [])];
    event.target.value = '';
    if (files.length === 0) return;
    const notPdf = files.find((f) => !f.name.toLowerCase().endsWith('.pdf'));
    if (notPdf) {
      setError(`«${notPdf.name}» مش PDF.`);
      return;
    }
    setError(null);
    setBusy('reading');
    try {
      const form = new FormData();
      files.forEach((f) => form.append('files', f, f.name));
      const result = await upload<ParseResult>('/imports/parse', form);
      setParsed(result);
      setChoices(initialChoices(result, me.today));
      setResults({});
      requestKey.current = newRequestKey();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(null);
    }
  }

  async function save() {
    if (!choices || reason) return;
    const selected = commitRows(rows, choices);
    setBusy('saving');
    setError(null);
    try {
      const outcomes = await api<ImportOutcome[]>('POST', '/imports/commit', { rows: selected.map((s) => s.body), remember },
        { idempotencyKey: requestKey.current });
      requestKey.current = newRequestKey();
      const byKey: Record<string, string | null> = {};
      selected.forEach((s, i) => { byKey[s.key] = outcomes[i]?.error ?? null; });
      setResults(byKey);
      const ok = outcomes.filter((o) => !o.error).length;
      const failed = outcomes.length - ok;
      notify(failed ? `انزادت ${ok} طلبية، و${failed} ما انزادت (شوف السبب بالجدول).` : `انزادت ${ok} طلبية`, failed ? 'warning' : 'success');
      void lists.reload(); // new areas
    } catch (e) {
      setError(`صار خطأ بالاستيراد: ${(e as Error).message}`);
    } finally {
      setBusy(null);
    }
  }

  const update = (change: (c: Choices) => Choices) => setChoices((c) => (c ? change({ ...c }) : c));

  return (
    <>
      <PageHeader title="استيراد طلبيات من PDF" />
      {lists.error && <LoadError message={`ما قدرنا نحمّل القوائم: ${lists.error}`} onRetry={lists.reload} />}
      {lists.data && drivers.length === 0 && <Alert severity="warning" sx={{ mb: 2 }}>ما في درايفرية فعّالين. زيد الدرايفر من صفحة الدرايفرية أوّل.</Alert>}
      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}

      {/* 1. Files */}
      <Paper sx={{ p: 2, mb: 2 }}>
        <Typography variant="subtitle1" fontWeight={700} gutterBottom>1. الملفات</Typography>
        <Typography color="text.secondary" sx={{ mb: 1.5 }}>اختار ملف «Start Driver Delivery Task List» (أو أكتر من ملف سوا).</Typography>
        <input ref={fileInput} type="file" accept="application/pdf,.pdf" multiple hidden onChange={(e) => void choose(e)} />
        <Button variant="contained" startIcon={<UploadFileIcon />} disabled={busy !== null} onClick={() => fileInput.current?.click()}>
          اختار ملفات PDF
        </Button>
        {busy === 'reading' && <LinearProgress sx={{ mt: 2 }} aria-label="عم نقرا الملفات" />}
        {parsed && choices && (
          <Stack spacing={1.5} sx={{ mt: 2 }}>
            {parsed.files.map((f, i) => (
              <Box key={`${f.fileName}-${i}`}>
                <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5} alignItems={{ sm: 'center' }}>
                  <Typography fontWeight={600} sx={{ flexGrow: 1 }} noWrap>{f.fileName}</Typography>
                  <Typography color="text.secondary">{`${f.rows.length} طلبية بمجموع ${money(f.rowsTotal, settings)}`}</Typography>
                  <TextField size="small" type="date" label="اليوم" value={choices.fileDates[i] ?? ''} disabled={done}
                    onChange={(e) => update((c) => ({ ...c, fileDates: c.fileDates.map((d, j) => (j === i ? e.target.value : d)) }))}
                    slotProps={{ inputLabel: { shrink: true } }} />
                </Stack>
                {f.rows.length === 0 && <Alert severity="warning" sx={{ mt: 1 }}>{`ما لقينا طلبيات بـ «${f.fileName}».`}</Alert>}
                {f.warnings.map((w) => <Alert key={w} severity="warning" sx={{ mt: 1 }}>{w}</Alert>)}
              </Box>
            ))}
          </Stack>
        )}
      </Paper>

      {parsed && choices && rows.length > 0 && (
        <>
          {/* 2. Drivers */}
          <Paper sx={{ p: 2, mb: 2 }}>
            <Typography variant="subtitle1" fontWeight={700} gutterBottom>2. مين الدرايفر؟</Typography>
            <Stack spacing={1.5}>
              {driverKeys.map(([key, shown]) => (
                <Stack key={key} direction={{ xs: 'column', sm: 'row' }} spacing={1.5} alignItems={{ sm: 'center' }}>
                  <Typography sx={{ minWidth: 200 }}>{`«${shown || 'بلا درايفر'}» (${rows.filter((r) => normalize(r.row.driver) === key).length} طلبية)`}</Typography>
                  <TextField size="small" select label="الدرايفر" value={choices.drivers[key] ?? ''} disabled={done} sx={{ minWidth: 220 }}
                    error={!choices.drivers[key]}
                    onChange={(e) => update((c) => ({ ...c, drivers: { ...c.drivers, [key]: e.target.value } }))}>
                    <MenuItem value="" disabled>اختار الدرايفر</MenuItem>
                    {drivers.map((d) => <MenuItem key={d.id} value={String(d.id)}>{d.name}</MenuItem>)}
                  </TextField>
                </Stack>
              ))}
            </Stack>
          </Paper>

          {/* 3. Areas */}
          <Paper sx={{ p: 2, mb: 2 }}>
            <Typography variant="subtitle1" fontWeight={700} gutterBottom>3. المناطق</Typography>
            <Typography variant="body2" color="text.secondary" sx={{ mb: 1.5 }}>
              {me.isAdmin ? 'اختار منطقة لكل عنوان (أو اعملو منطقة جديدة)' : 'اختار منطقة لكل عنوان (المدير بيقدر يعمل مناطق جديدة)'}
            </Typography>
            <Stack spacing={1.5}>
              {addressKeys.map(([key, shown]) => (
                <Stack key={key} direction={{ xs: 'column', sm: 'row' }} spacing={1.5} alignItems={{ sm: 'center' }}>
                  <Typography sx={{ minWidth: 200, flexGrow: 1 }}>{shown || '—'}</Typography>
                  <TextField size="small" select label="المنطقة" value={choices.areas[key] ?? ''} disabled={done} sx={{ minWidth: 220 }}
                    error={!choices.areas[key]}
                    onChange={(e) => update((c) => ({ ...c, areas: { ...c.areas, [key]: e.target.value } }))}>
                    <MenuItem value="" disabled>اختار منطقة</MenuItem>
                    {areas.map((a) => <MenuItem key={a.id} value={String(a.id)}>{a.name}</MenuItem>)}
                    {me.isAdmin && shown.trim() && <MenuItem value={NEW_AREA}>{`منطقة جديدة: «${shown.trim().slice(0, 100)}»`}</MenuItem>}
                  </TextField>
                </Stack>
              ))}
            </Stack>
          </Paper>

          {/* 4. Orders */}
          <Paper sx={{ p: 2, mb: 2 }}>
            <Typography variant="subtitle1" fontWeight={700} gutterBottom>4. الطلبيات</Typography>
            <TableContainer>
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell padding="checkbox" />
                    <TableCell>رقم الطلبية</TableCell>
                    <TableCell>الزبون</TableCell>
                    <TableCell>العنوان ← المنطقة</TableCell>
                    <TableCell>المبلغ</TableCell>
                    <TableCell>الحالة</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {rows.map((r) => {
                    const skipped = choices.skipped.has(r.key);
                    const area = choices.areas[normalize(r.row.address)];
                    const areaName = area === NEW_AREA ? `${r.row.address.trim()} (جديدة)` : areas.find((a) => String(a.id) === area)?.name;
                    const result = results[r.key];
                    return (
                      <TableRow key={r.key} sx={{ opacity: skipped ? 0.55 : 1 }}>
                        <TableCell padding="checkbox">
                          <Checkbox checked={!skipped} disabled={done}
                            slotProps={{ input: { 'aria-label': `استيراد ${r.row.issueNum}` } }}
                            onChange={(e) => update((c) => {
                              const next = new Set(c.skipped);
                              if (e.target.checked) next.delete(r.key); else next.add(r.key);
                              return { ...c, skipped: next };
                            })} />
                        </TableCell>
                        <TableCell><span dir="ltr">{r.row.issueNum}</span></TableCell>
                        <TableCell>
                          {r.row.customer}
                          <Typography variant="body2" color="text.secondary"><span dir="ltr">{r.row.phone}</span></Typography>
                        </TableCell>
                        <TableCell>
                          {r.row.address}
                          <Typography variant="body2" color={areaName ? 'text.secondary' : 'error'}>{`← ${areaName ?? 'بلا منطقة'}`}</Typography>
                        </TableCell>
                        <TableCell sx={{ whiteSpace: 'nowrap' }}>{money(r.row.amount, settings)}</TableCell>
                        <TableCell>
                          {r.key in results
                            ? result
                              ? <Chip size="small" color="error" label={`ما انزادت: ${result}`} />
                              : <Chip size="small" color="success" label="انزادت ✓" />
                            : r.duplicate
                              ? <Chip size="small" color="warning" label="موجودة من قبل" />
                              : skipped
                                ? <Chip size="small" label="متروكة" />
                                : areaName ? <Chip size="small" color="primary" variant="outlined" label="جاهزة" /> : <Chip size="small" color="error" variant="outlined" label="بلا منطقة" />}
                        </TableCell>
                      </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
            </TableContainer>

            {!done && (
              <Stack spacing={1.5} sx={{ mt: 2 }}>
                <FormControlLabel control={<Checkbox checked={remember} onChange={(e) => setRemember(e.target.checked)} />}
                  label="تذكّر هالاختيارات (الملفات الجاية بتتطابق لحالها)" />
                {reason && <Alert severity="info">{reason}</Alert>}
                {busy === 'saving' && <LinearProgress aria-label="عم نحفظ" />}
                <Box>
                  <Button variant="contained" size="large" disabled={!!reason || busy !== null} onClick={() => void save()}>
                    {`استيراد ${rows.filter((r) => !choices.skipped.has(r.key)).length} طلبية`}
                  </Button>
                </Box>
              </Stack>
            )}
            {done && (
              <Box sx={{ mt: 2 }}>
                <Button variant="outlined" onClick={() => { setParsed(null); setChoices(null); setResults({}); }}>استيراد ملفات تانية</Button>
              </Box>
            )}
          </Paper>
        </>
      )}
    </>
  );
}
