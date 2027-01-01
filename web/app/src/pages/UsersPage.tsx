import AddIcon from '@mui/icons-material/Add';
import DeleteIcon from '@mui/icons-material/Delete';
import EditIcon from '@mui/icons-material/Edit';
import KeyIcon from '@mui/icons-material/Key';
import {
  Button, Card, CardActions, CardContent, Chip, IconButton, Paper, Stack, Switch, Table, TableBody, TableCell, TableContainer,
  TableHead, TableRow, Tooltip, Typography, useMediaQuery, useTheme,
} from '@mui/material';
import { useState } from 'react';
import { api } from '../api/client';
import type { Me, UserRow } from '../api/types';
import { useConfirm } from '../components/ConfirmDialog';
import { useNotify } from '../components/Notify';
import { Empty, Loading, LoadError, PageHeader } from '../components/PageState';
import { useLoad } from '../components/useLoad';
import { PasswordDialog, roleLabel, UserDialog } from './UserDialogs';

export function UsersPage({ me }: { me: Me }) {
  const theme = useTheme();
  const wide = useMediaQuery(theme.breakpoints.up('md'));
  const notify = useNotify();
  const confirm = useConfirm();
  const users = useLoad(() => api<UserRow[]>('GET', '/users'));
  const [editing, setEditing] = useState<{ open: boolean; user: UserRow | null }>({ open: false, user: null });
  const [passwordFor, setPasswordFor] = useState<UserRow | null>(null);

  async function setDisabled(u: UserRow, disabled: boolean) {
    try {
      await api('PATCH', `/users/${u.id}/disabled`, { disabled });
      notify(disabled ? `توقّف ${u.fullName}` : `تفعّل ${u.fullName}`);
      await users.reload();
    } catch (e) {
      notify(`ما زبط: ${(e as Error).message}`, 'error');
    }
  }

  async function remove(u: UserRow) {
    const ok = await confirm({
      title: 'حذف مستخدم',
      message: `أكيد بدك تحذف ${u.fullName}؟ ما فيك ترجّعه. إذا بس بدك تمنعه يفوت، استعمل الإيقاف.`,
      confirmText: 'حذف',
      danger: true,
    });
    if (!ok) return;
    try {
      await api('DELETE', `/users/${u.id}`);
      notify(`انحذف ${u.fullName}`);
      await users.reload();
    } catch (e) {
      notify(`ما زبط: ${(e as Error).message}`, 'error');
    }
  }

  const isMe = (u: UserRow) => u.id === me.id;
  const name = (u: UserRow) => (
    <>
      {u.fullName}
      {isMe(u) && <Chip size="small" label="إنت" color="primary" variant="outlined" sx={{ ml: 1 }} />}
    </>
  );
  const status = (u: UserRow) => <Chip size="small" color={u.isDisabled ? 'default' : 'success'} label={u.isDisabled ? 'موقوف' : 'فعّال'} />;
  const actions = (u: UserRow) => (
    <>
      {!isMe(u) && (
        <Tooltip title={u.isDisabled ? 'تفعيل' : 'إيقاف'}>
          <Switch size="small" checked={!u.isDisabled} onChange={(e) => void setDisabled(u, !e.target.checked)}
            slotProps={{ input: { 'aria-label': `${u.isDisabled ? 'تفعيل' : 'إيقاف'} ${u.fullName}` } }} />
        </Tooltip>
      )}
      <Tooltip title="تعديل الاسم والصلاحية">
        <IconButton size="small" aria-label={`تعديل ${u.fullName}`} onClick={() => setEditing({ open: true, user: u })}><EditIcon fontSize="small" /></IconButton>
      </Tooltip>
      <Tooltip title="تغيير كلمة السر">
        <IconButton size="small" aria-label={`تغيير كلمة سر ${u.fullName}`} onClick={() => setPasswordFor(u)}><KeyIcon fontSize="small" /></IconButton>
      </Tooltip>
      {!isMe(u) && (
        <Tooltip title="حذف">
          <IconButton size="small" aria-label={`حذف ${u.fullName}`} onClick={() => void remove(u)}><DeleteIcon fontSize="small" /></IconButton>
        </Tooltip>
      )}
    </>
  );

  return (
    <>
      <PageHeader title="المستخدمين" actions={
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing({ open: true, user: null })}>مستخدم جديد</Button>
      } />
      {users.loading && !users.data && <Loading />}
      {users.error && <LoadError message={`ما قدرنا نحمّل المستخدمين: ${users.error}`} onRetry={users.reload} />}
      {users.data?.length === 0 && <Empty>ما في مستخدمين.</Empty>}

      {users.data && users.data.length > 0 && (wide ? (
        <TableContainer component={Paper}>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>الاسم</TableCell>
                <TableCell>اسم المستخدم</TableCell>
                <TableCell>الصلاحية</TableCell>
                <TableCell>الحالة</TableCell>
                <TableCell align="right" />
              </TableRow>
            </TableHead>
            <TableBody>
              {users.data.map((u) => (
                <TableRow key={u.id} hover>
                  <TableCell sx={{ fontWeight: 600 }}>{name(u)}</TableCell>
                  <TableCell><span dir="ltr">{u.userName}</span></TableCell>
                  <TableCell>{roleLabel[u.role] ?? u.role}</TableCell>
                  <TableCell>{status(u)}</TableCell>
                  <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>{actions(u)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      ) : (
        <Stack spacing={1.5}>
          {users.data.map((u) => (
            <Card key={u.id} variant="outlined">
              <CardContent sx={{ pb: 0 }}>
                <Stack direction="row" justifyContent="space-between" alignItems="center">
                  <Typography fontWeight={700} component="div">{name(u)}</Typography>
                  {status(u)}
                </Stack>
                <Typography color="text.secondary"><span dir="ltr">{u.userName}</span> · {roleLabel[u.role] ?? u.role}</Typography>
              </CardContent>
              <CardActions sx={{ justifyContent: 'flex-end' }}>{actions(u)}</CardActions>
            </Card>
          ))}
        </Stack>
      ))}

      <UserDialog open={editing.open} user={editing.user} onClose={(saved) => {
        const wasNew = editing.user === null;
        setEditing({ open: false, user: editing.user });
        if (saved) {
          notify(wasNew ? 'انزاد المستخدم' : 'انحفظ');
          void users.reload();
        }
      }} />
      <PasswordDialog user={passwordFor} onClose={(saved) => {
        setPasswordFor(null);
        if (saved) notify('تغيّرت كلمة السر');
      }} />
    </>
  );
}
