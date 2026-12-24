'use client';

import { Alert, Button } from '@mui/material';
import NextLink from 'next/link';
import { getErrorMessage, isPlanLimit } from '../../../core/api/errors';
import { usePermission } from '../../../core/auth';

/** An error under a form or in place of a page. A plan limit is a notice with a way to upgrade, not a failure. */
export function ErrorNotice({ error }: { error: unknown }) {
  const canUpgrade = usePermission('billing.view');
  if (!error) return null;
  if (!isPlanLimit(error)) return <Alert severity="error" sx={{ mb: 2 }}>{getErrorMessage(error)}</Alert>;
  return (
    <Alert severity="info" sx={{ mb: 2 }} action={canUpgrade ? <Button color="inherit" size="small" component={NextLink} href="/billing">See plans</Button> : undefined}>
      {getErrorMessage(error)}
    </Alert>
  );
}
