import { Link, TextField } from '@mui/material';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { api } from '../../core/api';
import type { SessionResponse } from '../../core/api';
import { AuthForm } from './AuthForm';
import type { Challenge } from './useSignIn';

interface Props {
  challenge: Challenge;
  onSession: (session: SessionResponse) => void;
  /** Null when the first step can't be repeated, such as an invitation that is used now. */
  onRestart: (() => void) | null;
}

/** The second step of every sign-in. */
export function TwoStepForm({ challenge, onSession, onRestart }: Props) {
  const [recovery, setRecovery] = useState(false);
  const [code, setCode] = useState('');
  const verify = useMutation({ mutationFn: () => api.post<SessionResponse>('/auth/login/two-step', { token: challenge.token, code }), onSuccess: onSession, onError: () => setCode('') });
  const change = () => { setRecovery(!recovery); setCode(''); verify.reset(); };
  return (
    <AuthForm title="Two-step verification" submitLabel="Verify" busy={verify.isPending} error={verify.error} onSubmit={() => verify.mutate()}
      description={recovery ? 'Enter one of the recovery codes you saved. Each works once.' : 'Enter the 6-digit code from your authenticator app.'}
      footer={onRestart ? <Link component="button" type="button" onClick={onRestart}>Start again</Link> : <Link href="/login">Back to sign in</Link>}>
      {recovery
        ? <TextField key="recovery" label="Recovery code" required autoFocus autoComplete="off" value={code} onChange={(e) => setCode(e.target.value)} slotProps={{ htmlInput: { maxLength: 40, autoCapitalize: 'none', spellCheck: false } }} />
        : <TextField key="app" label="Code" required autoFocus autoComplete="one-time-code" value={code} onChange={(e) => setCode(e.target.value)} slotProps={{ htmlInput: { inputMode: 'numeric', maxLength: 10 } }} />}
      <Link component="button" type="button" variant="body2" onClick={change} sx={{ justifySelf: 'start' }}>{recovery ? 'Use the authenticator app' : 'Lost your phone? Use a recovery code'}</Link>
    </AuthForm>
  );
}
