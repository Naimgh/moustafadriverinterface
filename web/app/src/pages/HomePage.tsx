import AddIcon from '@mui/icons-material/Add';
import CheckCircleIcon from '@mui/icons-material/CheckCircle';
import Inventory2Icon from '@mui/icons-material/Inventory2';
import LocalShippingIcon from '@mui/icons-material/LocalShipping';
import PaymentsIcon from '@mui/icons-material/Payments';
import PointOfSaleIcon from '@mui/icons-material/PointOfSale';
import UploadFileIcon from '@mui/icons-material/UploadFile';
import {
  Avatar, Box, Button, Chip, Grid, LinearProgress, Paper, Stack, Typography,
} from '@mui/material';
import { useEffect } from 'react';
import { useNavigate } from 'react-router';
import { api } from '../api/client';
import type { DaySummary, Me, SettlementRow } from '../api/types';
import { Empty, Loading, LoadError } from '../components/PageState';
import { useLoad } from '../components/useLoad';
import { money } from '../format';

interface Dashboard {
  date: string;
  summary: DaySummary;
}

/** Today at a glance: totals, each driver's progress, and quick links. Refreshes every minute. */
export function HomePage({ me }: { me: Me }) {
  const navigate = useNavigate();
  const settings = me.settings;
  const data = useLoad(() => Promise.all([
    api<Dashboard>('GET', '/dashboard'),
    api<SettlementRow[]>('GET', '/settlements'),
  ]));

  useEffect(() => {
    const timer = setInterval(() => void data.reload(), 60_000);
    return () => clearInterval(timer);
  }, [data.reload]);

  const summary = data.data?.[0].summary;
  const day = data.data?.[0].date ?? me.today;
  const drivers = (data.data?.[1] ?? []).filter((r) => r.summary.total > 0);

  const cards = summary ? [
    { title: 'طلبيات اليوم', value: String(summary.total), icon: <Inventory2Icon />, color: 'primary.main' },
    { title: 'الواصلة', value: String(summary.delivered), icon: <CheckCircleIcon />, color: 'success.main' },
    { title: 'قيد التوصيل', value: String(summary.assigned), icon: <LocalShippingIcon />, color: 'warning.main' },
    { title: 'الصافي المطلوب', value: money(summary.net, settings), icon: <PaymentsIcon />, color: 'secondary.main' },
  ] : [];

  return (
    <>
      <Stack direction="row" alignItems="center" justifyContent="space-between" flexWrap="wrap" gap={1} sx={{ mb: 2 }}>
        <Typography variant="h5" component="h1" fontWeight={700}>{settings.companyName}</Typography>
        <Stack direction="row" gap={1} flexWrap="wrap">
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => navigate('/orders')}>الطلبيات</Button>
          <Button variant="outlined" startIcon={<UploadFileIcon />} onClick={() => navigate('/import')}>استيراد</Button>
          <Button variant="outlined" startIcon={<PointOfSaleIcon />} onClick={() => navigate('/settlements')}>التسكير</Button>
        </Stack>
      </Stack>

      {data.loading && !data.data && <Loading />}
      {data.error && <LoadError message={data.error} onRetry={data.reload} />}

      {summary && (
        <>
          <Grid container spacing={2}>
            {cards.map((c) => (
              <Grid key={c.title} size={{ xs: 12, sm: 6, md: 3 }}>
                <Paper sx={{ p: 2 }}>
                  <Stack direction="row" spacing={2} alignItems="center">
                    <Avatar sx={{ bgcolor: c.color }}>{c.icon}</Avatar>
                    <Box>
                      <Typography variant="body2" color="text.secondary">{c.title}</Typography>
                      <Typography variant="h5" fontWeight={700}>{c.value}</Typography>
                    </Box>
                  </Stack>
                </Paper>
              </Grid>
            ))}
          </Grid>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 2 }}>
            {`أرقام اليوم (${day}). الصافي = المقبوض من الطلبيات الواصلة ناقص عمولة الدرايفرية.`}
          </Typography>

          <Paper sx={{ p: 2, mt: 2 }}>
            <Typography variant="subtitle1" fontWeight={700} gutterBottom>الدرايفرية اليوم</Typography>
            {drivers.length === 0 && <Empty>لسا ما في طلبيات اليوم.</Empty>}
            <Stack spacing={2}>
              {drivers.map((r) => {
                const done = r.summary.delivered + r.summary.returned;
                const percent = r.summary.total ? Math.round((done / r.summary.total) * 100) : 0;
                return (
                  <Box key={r.driverId} onClick={() => navigate(`/orders?driver=${r.driverId}`)} sx={{ cursor: 'pointer' }}>
                    <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
                      <Typography fontWeight={600}>{r.driverName}</Typography>
                      <Stack direction="row" gap={1} alignItems="center">
                        <Typography variant="body2" color="text.secondary">
                          {`${r.summary.delivered} وصلت · ${r.summary.returned} رجعت · ${r.summary.assigned} قيد التوصيل`}
                        </Typography>
                        {r.isSettled && <Chip size="small" color="success" label="مسكّر" />}
                      </Stack>
                    </Stack>
                    <LinearProgress variant="determinate" value={percent} sx={{ height: 8, borderRadius: 4, mt: 0.5 }}
                      aria-label={`${r.driverName}: ${percent}%`} />
                  </Box>
                );
              })}
            </Stack>
          </Paper>
        </>
      )}
    </>
  );
}
