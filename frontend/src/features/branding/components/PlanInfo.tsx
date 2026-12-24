import { Alert, Button } from '@mui/material';
import NextLink from 'next/link';
import type { ReactNode } from 'react';
import { usePermission } from '../../../core/auth';

/** The plan doesn't include this. Unlike an error, it is known before anything is tried. */
export function PlanInfo({ children }: { children: ReactNode }) {
  const canUpgrade = usePermission('billing.view');
  return <Alert severity="info" sx={{ mb: 2 }} action={canUpgrade ? <Button color="inherit" size="small" component={NextLink} href="/billing">See plans</Button> : undefined}>{children}</Alert>;
}
