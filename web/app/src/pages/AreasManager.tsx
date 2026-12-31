import DeleteIcon from '@mui/icons-material/Delete';
import EditIcon from '@mui/icons-material/Edit';
import {
  Button, Chip, IconButton, List, ListItem, ListItemText, Paper, Stack, Switch, TextField, Tooltip, Typography,
} from '@mui/material';
import { useState, type FormEvent } from 'react';
import { api } from '../api/client';
import type { Area } from '../api/types';
import { useConfirm } from '../components/ConfirmDialog';
import { useNotify } from '../components/Notify';
import { Empty, Loading, LoadError } from '../components/PageState';
import { useLoad } from '../components/useLoad';

/** The fixed list of delivery areas (admin). An area with orders can be stopped, not deleted. */
export function AreasManager() {
  const notify = useNotify();
  const confirm = useConfirm();
  const areas = useLoad(() => api<Area[]>('GET', '/areas'));
  const [newName, setNewName] = useState('');
  const [editing, setEditing] = useState<{ id: number; name: string } | null>(null);
  const [busy, setBusy] = useState(false);

  async function run(action: () => Promise<unknown>, success: string) {
    setBusy(true);
    try {
      await action();
      notify(success);
      await areas.reload();
      return true;
    } catch (e) {
      notify((e as Error).message, 'error');
      return false;
    } finally {
      setBusy(false);
    }
  }

  async function add(event: FormEvent) {
    event.preventDefault();
    const name = newName.trim();
    if (!name) return;
    if (await run(() => api('POST', '/areas', { name }), `انزادت «${name}»`)) setNewName('');
  }

  async function rename(event: FormEvent) {
    event.preventDefault();
    if (!editing || !editing.name.trim()) return;
    if (await run(() => api('PUT', `/areas/${editing.id}`, { name: editing.name.trim() }), 'انحفظ الاسم')) setEditing(null);
  }

  async function remove(area: Area) {
    const ok = await confirm({ title: 'حذف منطقة', message: `أكيد بدك تحذف «${area.name}»؟`, confirmText: 'حذف', danger: true });
    if (ok) await run(() => api('DELETE', `/areas/${area.id}`), `انحذفت «${area.name}»`);
  }

  return (
    <Paper sx={{ p: { xs: 2, md: 3 } }}>
      <Typography variant="subtitle1" fontWeight={700} gutterBottom>المناطق</Typography>
      <form onSubmit={add}>
        <Stack direction="row" spacing={1} sx={{ mb: 2, maxWidth: 560 }}>
          <TextField size="small" placeholder="اسم منطقة جديدة" value={newName} onChange={(e) => setNewName(e.target.value)} fullWidth
            slotProps={{ htmlInput: { 'aria-label': 'اسم منطقة جديدة', maxLength: 100 } }} />
          <Button type="submit" variant="contained" disabled={busy || !newName.trim()}>زيد</Button>
        </Stack>
      </form>

      {areas.loading && !areas.data && <Loading />}
      {areas.error && <LoadError message={`ما قدرنا نحمّل المناطق: ${areas.error}`} onRetry={areas.reload} />}
      {areas.data?.length === 0 && <Empty>لسا ما في مناطق. زيد أوّل منطقة فوق.</Empty>}
      {areas.data && areas.data.length > 0 && (
        <List dense disablePadding sx={{ maxWidth: 560 }}>
          {areas.data.map((area) =>
            editing?.id === area.id ? (
              <ListItem key={area.id} disableGutters>
                <form onSubmit={rename} style={{ width: '100%' }}>
                  <Stack direction="row" spacing={1}>
                    <TextField size="small" value={editing.name} autoFocus fullWidth
                      onChange={(e) => setEditing({ ...editing, name: e.target.value })}
                      slotProps={{ htmlInput: { 'aria-label': 'الاسم الجديد', maxLength: 100 } }} />
                    <Button type="submit" variant="contained" disabled={busy || !editing.name.trim()}>حفظ</Button>
                    <Button onClick={() => setEditing(null)}>إلغاء</Button>
                  </Stack>
                </form>
              </ListItem>
            ) : (
              <ListItem key={area.id} disableGutters divider
                secondaryAction={
                  <Stack direction="row" alignItems="center">
                    <Tooltip title={area.isActive ? 'إيقاف' : 'تفعيل'}>
                      <Switch size="small" checked={area.isActive} disabled={busy}
                        slotProps={{ input: { 'aria-label': `${area.isActive ? 'إيقاف' : 'تفعيل'} ${area.name}` } }}
                        onChange={(e) => void run(() => api('PATCH', `/areas/${area.id}/active`, { isActive: e.target.checked }),
                          e.target.checked ? `تفعّلت «${area.name}»` : `توقّفت «${area.name}»`)} />
                    </Tooltip>
                    <Tooltip title="تغيير الاسم">
                      <IconButton size="small" aria-label={`تغيير اسم ${area.name}`} onClick={() => setEditing({ id: area.id, name: area.name })}>
                        <EditIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                    <Tooltip title="حذف">
                      <IconButton size="small" aria-label={`حذف ${area.name}`} onClick={() => void remove(area)}>
                        <DeleteIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  </Stack>
                }>
                <ListItemText
                  primary={<>{area.name}{!area.isActive && <Chip label="موقوفة" size="small" sx={{ ml: 1 }} />}</>}
                  sx={{ pr: 16 }}
                />
              </ListItem>
            ),
          )}
        </List>
      )}
    </Paper>
  );
}
