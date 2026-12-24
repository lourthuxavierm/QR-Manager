import { Button, Dialog, DialogActions, DialogContent, DialogContentText, DialogTitle, TextField } from '@mui/material';
import { useId, useState } from 'react';
import type { ReactNode } from 'react';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import type { Proof } from '../api';

interface Props {
  title: string;
  message: ReactNode;
  submitLabel: string;
  /** Also ask for a code from the authenticator app. */
  withCode: boolean;
  danger?: boolean;
  busy: boolean;
  error: unknown;
  onSubmit: (proof: Proof) => void;
  onClose: () => void;
}

/** Asks for the password, and a code, before the protection of the account changes. */
export function ProofDialog({ title, message, submitLabel, withCode, danger, busy, error, onSubmit, onClose }: Props) {
  const id = useId();
  const [password, setPassword] = useState('');
  const [code, setCode] = useState('');
  return (
    <Dialog open onClose={busy ? undefined : onClose} maxWidth="xs" fullWidth aria-labelledby={id} slotProps={{ paper: { component: 'form', onSubmit: (e: React.FormEvent) => { e.preventDefault(); onSubmit({ password, code }); } } }}>
      <DialogTitle id={id}>{title}</DialogTitle>
      <DialogContent sx={{ display: 'grid', gap: 2 }}>
        <DialogContentText>{message}</DialogContentText>
        <ErrorNotice error={error} />
        <TextField type="password" label="Password" required autoFocus autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} />
        {withCode ? <TextField label="Code" required autoComplete="one-time-code" helperText="From your authenticator app, or a recovery code" value={code} onChange={(e) => setCode(e.target.value)} slotProps={{ htmlInput: { maxLength: 40, autoCapitalize: 'none', spellCheck: false } }} /> : null}
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={busy}>Cancel</Button>
        <Button type="submit" variant="contained" color={danger ? 'error' : 'primary'} disabled={busy}>{submitLabel}</Button>
      </DialogActions>
    </Dialog>
  );
}
