'use client';

import { Box, Button, Paper, TextField, Typography } from '@mui/material';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { api } from '../../../core/api';
import { useAuthStore } from '../../../core/auth';
import type { SessionUser } from '../../../core/auth';
import { signOut } from '../../../core/auth/session';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { useSave } from '../../../shared/hooks/useSave';
import { GoogleCard } from '../components/GoogleCard';
import { TwoStepCard } from '../components/TwoStepCard';
import { cardSx, useTwoStep } from '../api';
import { SetPasswordNotice } from '../components/SetPasswordNotice';

export function AccountPage() {
  const router = useRouter();
  const user = useAuthStore((s) => s.user)!;
  const setUser = useAuthStore((s) => s.setUser);
  const hasPassword = useTwoStep().data?.hasPassword ?? true;
  const [name, setName] = useState(user.name);
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const rename = useSave({ save: () => api.put<SessionUser>('/auth/me', { name }), refresh: ['members'], success: 'Name saved.', onDone: setUser });
  const change = useSave({ save: () => api.post('/auth/change-password', { currentPassword: current, newPassword: next }), refresh: [], onDone: () => void signOut().then(() => router.replace('/login?changed=1')) });
  return (
    <>
      <PageHeader title="My account" description={user.email} />
      <Paper variant="outlined" component="form" onSubmit={(e) => { e.preventDefault(); rename.mutate(); }} sx={cardSx}>
        <Typography variant="h5" component="h2">Profile</Typography>
        <ErrorNotice error={rename.error} />
        <TextField label="Name" required autoComplete="name" value={name} onChange={(e) => setName(e.target.value)} slotProps={{ htmlInput: { maxLength: 200 } }} />
        <Box><Button type="submit" variant="contained" disabled={rename.isPending || name.trim() === user.name}>Save name</Button></Box>
      </Paper>
      {hasPassword ? <Paper variant="outlined" component="form" onSubmit={(e) => { e.preventDefault(); change.mutate(); }} sx={cardSx}>
        <Typography variant="h5" component="h2">Password</Typography>
        <ErrorNotice error={change.error} />
        <TextField type="password" label="Current password" required autoComplete="current-password" value={current} onChange={(e) => setCurrent(e.target.value)} />
        <TextField type="password" label="New password" required autoComplete="new-password" helperText="At least 10 characters. You will sign in again on every device." value={next} onChange={(e) => setNext(e.target.value)} />
        <Box><Button type="submit" variant="contained" disabled={change.isPending}>Change password</Button></Box>
      </Paper> : <Paper variant="outlined" sx={cardSx}><Typography variant="h5" component="h2">Password</Typography><SetPasswordNotice /></Paper>}
      <TwoStepCard />
      <GoogleCard />
    </>
  );
}
