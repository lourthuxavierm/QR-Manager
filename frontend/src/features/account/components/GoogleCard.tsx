import { Alert, Box, Button, Paper, Typography } from '@mui/material';
import { useRouter, useSearchParams } from 'next/navigation';
import { useEffect, useRef, useState } from 'react';
import { getErrorMessage } from '../../../core/api';
import { useNotify } from '../../../shared/hooks/useNotify';
import { useSave } from '../../../shared/hooks/useSave';
import { formatDate } from '../../../shared/utils/format';
import { goToProvider, useGoogleAvailable } from '../../auth/GoogleButton';
import { accountApi, cardSx, useLinkedLogins, useTwoStep } from '../api';
import { ProofDialog } from './ProofDialog';

/** Link or unlink a Google account. Hidden when Google sign-in is not set up and nothing is linked. */
export function GoogleCard() {
  const available = useGoogleAvailable();
  const { data: logins, refetch } = useLinkedLogins();
  const hasPassword = useTwoStep().data?.hasPassword ?? true;
  const [asking, setAsking] = useState(false);
  const problem = useReturnFromGoogle(refetch);
  const linked = logins?.find((l) => l.provider === 'google');
  const link = useSave({ save: accountApi.linkGoogle, refresh: [], onDone: goToProvider });
  const unlink = useSave({ save: accountApi.unlinkGoogle, refresh: ['linked-logins'], success: 'Your Google account was unlinked.', onDone: () => setAsking(false) });
  if (!logins || (!available && !linked)) return null;
  const action = linked ? unlink : link;
  const close = () => { setAsking(false); link.reset(); unlink.reset(); };
  return (
    <Paper variant="outlined" sx={cardSx}>
      <Typography variant="h5" component="h2">Sign in with Google</Typography>
      {problem ? <Alert severity="error">{problem}</Alert> : null}
      <Typography color="textSecondary">{linked ? `Linked to ${linked.email ?? 'a Google account'} since ${formatDate(linked.linkedAt)}.` : 'Link your Google account to sign in without typing your password.'}</Typography>
      {hasPassword
        ? <Box><Button variant="outlined" color={linked ? 'error' : 'primary'} onClick={() => setAsking(true)}>{linked ? 'Unlink' : 'Link Google account'}</Button></Box>
        : <Typography variant="body2" color="textSecondary">Google is your only way to sign in. Set a password before you unlink it.</Typography>}
      {asking ? <ProofDialog title={linked ? 'Unlink your Google account?' : 'Link your Google account'} message={linked ? 'You will sign in with your password.' : 'Enter your password, then choose the Google account.'} submitLabel={linked ? 'Unlink' : 'Continue to Google'} danger={!!linked} withCode={false} busy={action.isPending} error={action.error} onSubmit={(proof) => action.mutate(proof)} onClose={close} /> : null}
    </Paper>
  );
}

/** Google sends the person back to this page. Finishes the link once and cleans the address. */
function useReturnFromGoogle(reload: () => Promise<unknown>): string | null {
  const router = useRouter();
  const notify = useNotify();
  const outcome = useSearchParams().get('google');
  const finished = useRef(false);
  const [problem, setProblem] = useState<string | null>(null);
  useEffect(() => {
    if (outcome !== 'answered' || finished.current) return;
    finished.current = true;
    accountApi.finishGoogleLink()
      .then(async () => { await reload(); notify.success('Your Google account is linked.'); }, (e: unknown) => setProblem(getErrorMessage(e)))
      .finally(() => router.replace('/account'));
  }, [outcome, notify, reload, router]);
  if (outcome === 'cancelled') return 'You closed the Google sign-in. Nothing was linked.';
  return outcome === 'failed' ? 'Google sign-in didn’t work. Try again in a moment.' : problem;
}
