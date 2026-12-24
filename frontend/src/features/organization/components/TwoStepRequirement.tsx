import { FormControlLabel, Paper, Switch, Typography } from '@mui/material';
import NextLink from 'next/link';
import { useState } from 'react';
import { useAuthStore } from '../../../core/auth';
import { ConfirmDialog } from '../../../shared/components/ConfirmDialog/ConfirmDialog';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { useSave } from '../../../shared/hooks/useSave';
import { useTwoStep } from '../../account/api';
import { organizationApi } from '../api';
import type { Organization } from '../api';

/** The owner's switch. Other members only read whether it is on. */
export function TwoStepRequirement({ organization }: { organization: Organization }) {
  const isOwner = useAuthStore((s) => !!s.user?.isOwner);
  const own = useTwoStep().data;
  const [asking, setAsking] = useState(false);
  const required = organization.requireTwoStep;
  const save = useSave({ save: organizationApi.requireTwoStep, refresh: ['organization', 'two-step'], success: required ? 'Two-step verification is optional now.' : 'Every member now needs two-step verification.', onDone: () => setAsking(false) });
  const blocked = !required && own?.enabled === false;
  return (
    <Paper variant="outlined" sx={{ p: { xs: 2, md: 3 }, mt: 3, borderRadius: 2, maxWidth: 640, display: 'grid', gap: 1 }}>
      <Typography variant="h5" component="h2">Security</Typography>
      <ErrorNotice error={save.error} />
      {isOwner
        ? <FormControlLabel control={<Switch checked={required} disabled={save.isPending || blocked} onChange={() => (required ? save.mutate(false) : setAsking(true))} />} label="Require two-step verification for every member" />
        : <Typography>{required ? 'Two-step verification is required for every member.' : 'Two-step verification is optional.'}</Typography>}
      <Typography variant="body2" color="textSecondary">
        {blocked && isOwner ? <>Turn it on for <NextLink href="/account">your own account</NextLink> first.</> : 'Members without it are asked to set it up and can’t open anything else until then. API keys and printed codes are not affected.'}
      </Typography>
      <ConfirmDialog open={asking} title="Require two-step verification?" message="Members who don’t use it yet lose access until they set it up. They can do that themselves the next time they open the app." confirmLabel="Require it" loading={save.isPending} onConfirm={() => save.mutate(true)} onCancel={() => setAsking(false)} />
    </Paper>
  );
}
