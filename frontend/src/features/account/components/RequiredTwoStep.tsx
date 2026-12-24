import { Alert } from '@mui/material';
import { useAuthStore } from '../../../core/auth';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { TwoStepCard } from './TwoStepCard';

/** In place of every page while the organization requires two-step verification and this person has not turned it on. The API refuses the data as well. */
export function RequiredTwoStep() {
  const organization = useAuthStore((s) => s.user?.organizationName);
  return (
    <>
      <PageHeader title="Turn on two-step verification" />
      <Alert severity="info" sx={{ mb: 3, maxWidth: 560 }}>{organization} requires two-step verification for every member. Set it up to continue. It takes about a minute and you need an authenticator app on your phone.</Alert>
      <TwoStepCard />
    </>
  );
}
