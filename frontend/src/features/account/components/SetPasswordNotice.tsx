import { Alert, Box, Button, Typography } from '@mui/material';
import { api } from '../../../core/api';
import { useAuthStore } from '../../../core/auth';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { useSave } from '../../../shared/hooks/useSave';

/** For accounts made with Google. The link proves that the mailbox is theirs, so no other check is needed. */
export function SetPasswordNotice({ reason }: { reason?: string }) {
  const email = useAuthStore((s) => s.user?.email);
  const send = useSave({ save: () => api.post('/auth/forgot-password', { email }), refresh: [] });
  if (send.isSuccess) return <Alert severity="success">We sent a link to {email}. It works for one hour. You will sign in again after you set the password.</Alert>;
  return (
    <>
      <Typography color="textSecondary">You sign in with Google and have no password. {reason}</Typography>
      <ErrorNotice error={send.error} />
      <Box><Button variant="outlined" disabled={send.isPending} onClick={() => send.mutate()}>Email me a link to set a password</Button></Box>
    </>
  );
}
