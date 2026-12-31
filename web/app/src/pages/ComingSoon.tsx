import ConstructionIcon from '@mui/icons-material/Construction';
import { Paper, Stack, Typography } from '@mui/material';

/** Placeholder for screens that are not moved to the new app yet (P5 builds them one by one). */
export function ComingSoon({ title }: { title: string }) {
  return (
    <Paper sx={{ p: 4 }}>
      <Stack spacing={1.5} alignItems="center" textAlign="center">
        <ConstructionIcon color="action" sx={{ fontSize: 48 }} />
        <Typography variant="h6" component="h1">
          {title}
        </Typography>
        <Typography color="text.secondary">هالصفحة عم تنبنى بالنسخة الجديدة. لهلّق استعمل التطبيق القديم.</Typography>
      </Stack>
    </Paper>
  );
}
