import { Alert } from '@mui/material';
import { useAuthStore } from '../../../core/auth';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { TwoStepCard } from './TwoStepCard';

/** In place of every page while this person must turn on two-step verification. The API refuses the data as well. */
export function RequiredTwoStep() {
  const user = useAuthStore((s) => s.user);
  return (
    <>
      <PageHeader title="Turn on two-step verification" />
      <Alert severity="info" sx={{ mb: 3, maxWidth: 560 }}>{user?.isPlatformAdmin ? 'Platform administrators must use two-step verification.' : `${user?.organizationName} requires two-step verification for every member.`} Set it up to continue. It takes about a minute and you need an authenticator app on your phone.</Alert>
      <TwoStepCard />
    </>
  );
}
