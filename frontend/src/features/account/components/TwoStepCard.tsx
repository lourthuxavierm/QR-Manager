import { Alert, Box, Button, Paper, TextField, Typography } from '@mui/material';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { api } from '../../../core/api';
import { useAuthStore } from '../../../core/auth';
import type { SessionUser } from '../../../core/auth';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { QueryBoundary } from '../../../shared/components/QueryBoundary/QueryBoundary';
import { useSave } from '../../../shared/hooks/useSave';
import { QrImage, useQrSvg } from '../../qr-codes/components/QrPreview';
import { DEFAULT_DESIGN } from '../../qr-codes/types';
import { accountApi, cardSx, useTwoStep } from '../api';
import type { Proof, TwoStepSetup, TwoStepStatus } from '../api';
import { ProofDialog } from './ProofDialog';
import { RecoveryCodeList } from './RecoveryCodeList';
import { SetPasswordNotice } from './SetPasswordNotice';

/** Two-step verification of the signed-in person: turn on, move to another phone, new recovery codes, turn off. */
export function TwoStepCard() {
  return (
    <Paper variant="outlined" sx={cardSx}>
      <Typography variant="h5" component="h2">Two-step verification</Typography>
      <QueryBoundary query={useTwoStep()}>{(status) => <TwoStepSettings status={status} />}</QueryBoundary>
    </Paper>
  );
}

type Ask = 'setup' | 'codes' | 'off';

function TwoStepSettings({ status }: { status: TwoStepStatus }) {
  const client = useQueryClient();
  const [ask, setAsk] = useState<Ask | null>(null);
  const [setup, setSetup] = useState<TwoStepSetup | null>(null);
  const [codes, setCodes] = useState<string[] | null>(null);
  const close = () => { setAsk(null); begin.reset(); renew.reset(); turnOff.reset(); };
  const begin = useSave({ save: accountApi.setUpTwoStep, refresh: [], onDone: (s) => { close(); setSetup(s); } });
  const renew = useSave({ save: accountApi.newRecoveryCodes, refresh: ['two-step'], onDone: (r) => { close(); setCodes(r.recoveryCodes); } });
  const turnOff = useSave({ save: accountApi.turnOffTwoStep, refresh: ['two-step', 'members'], success: 'Two-step verification is off.', onDone: close });

  const finished = async () => {
    setCodes(null);
    // The organization may have waited for this: read the permissions again, then everything that was refused before.
    const user = await api.get<SessionUser>('/auth/me').catch(() => null);
    if (user) useAuthStore.getState().setUser(user);
    await client.invalidateQueries();
  };

  if (codes) return <RecoveryCodeList codes={codes} onDone={() => void finished()} />;
  if (setup) return <ConfirmSetup setup={setup} onCancel={() => setSetup(null)} onConfirmed={(list) => { setSetup(null); setCodes(list); }} />;
  if (!status.hasPassword && !status.enabled) return <SetPasswordNotice reason="Set one before you turn on two-step verification." />;

  const dialogs: Record<Ask, { title: string; message: string; submitLabel: string; danger?: boolean; action: { mutate: (proof: Proof) => void; isPending: boolean; error: unknown } }> = {
    setup: status.enabled
      ? { title: 'Move to another phone', message: 'Your current app keeps working until the new one is confirmed.', submitLabel: 'Continue', action: begin }
      : { title: 'Turn on two-step verification', message: 'Enter your password to continue.', submitLabel: 'Continue', action: begin },
    codes: { title: 'Get new recovery codes?', message: 'The old codes stop working.', submitLabel: 'Get new codes', action: renew },
    off: { title: 'Turn off two-step verification?', message: 'Your account will be protected by your password only.', submitLabel: 'Turn off', danger: true, action: turnOff },
  };
  const dialog = ask ? dialogs[ask] : null;
  return (
    <>
      <Typography color="textSecondary">
        {status.enabled ? 'On. You enter a code from your authenticator app each time you sign in.' : 'Off. Turn it on to need a code from your phone as well as your password when you sign in.'}
      </Typography>
      {status.enabled ? (
        <>
          {status.recoveryCodesLeft < 4 ? <Alert severity="warning">You have {status.recoveryCodesLeft} recovery codes left. Get new ones.</Alert> : <Typography variant="body2">{status.recoveryCodesLeft} recovery codes left</Typography>}
          <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1 }}>
            <Button variant="outlined" onClick={() => setAsk('codes')}>New recovery codes</Button>
            <Button variant="outlined" onClick={() => setAsk('setup')}>Move to another phone</Button>
            {status.requiredBy ? null : <Button color="error" onClick={() => setAsk('off')}>Turn off</Button>}
          </Box>
          {status.requiredBy ? <Typography variant="body2" color="textSecondary">{status.requiredBy} requires two-step verification, so it can’t be turned off.</Typography> : null}
        </>
      ) : <Box><Button variant="contained" onClick={() => setAsk('setup')}>Turn on</Button></Box>}
      {dialog ? <ProofDialog key={ask} title={dialog.title} message={dialog.message} submitLabel={dialog.submitLabel} danger={dialog.danger} withCode={status.enabled} busy={dialog.action.isPending} error={dialog.action.error} onSubmit={(proof) => dialog.action.mutate(proof)} onClose={close} /> : null}
    </>
  );
}

function ConfirmSetup({ setup, onCancel, onConfirmed }: { setup: TwoStepSetup; onCancel: () => void; onConfirmed: (codes: string[]) => void }) {
  const [code, setCode] = useState('');
  // Drawn in the browser: the key never goes to an image service.
  const svg = useQrSvg(setup.uri, DEFAULT_DESIGN);
  const confirm = useSave({ save: () => accountApi.confirmTwoStep(code), refresh: ['two-step', 'members'], success: 'Two-step verification is on.', onDone: (r) => onConfirmed(r.recoveryCodes) });
  return (
    <Box component="form" onSubmit={(e) => { e.preventDefault(); confirm.mutate(); }} sx={{ display: 'grid', gap: 2 }}>
      <Typography>1. Scan this code with an authenticator app, such as Google Authenticator or Microsoft Authenticator.</Typography>
      <QrImage svg={svg} alt="QR code for your authenticator app" size={220} />
      <Box>
        <Typography variant="body2" color="textSecondary">Can’t scan it? Enter this key in the app:</Typography>
        <Typography sx={{ fontFamily: 'monospace', overflowWrap: 'anywhere' }}>{setup.key.match(/.{1,4}/g)?.join(' ')}</Typography>
      </Box>
      <Typography>2. Enter the 6-digit code the app shows.</Typography>
      <ErrorNotice error={confirm.error} />
      <TextField label="Code" required autoFocus autoComplete="one-time-code" value={code} onChange={(e) => setCode(e.target.value)} slotProps={{ htmlInput: { inputMode: 'numeric', maxLength: 10 } }} />
      <Box sx={{ display: 'flex', gap: 1 }}>
        <Button type="submit" variant="contained" disabled={confirm.isPending}>Confirm</Button>
        <Button onClick={onCancel} disabled={confirm.isPending}>Cancel</Button>
      </Box>
    </Box>
  );
}
