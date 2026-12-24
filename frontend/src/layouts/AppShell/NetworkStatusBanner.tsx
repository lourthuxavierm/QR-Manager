import CloudOffIcon from '@mui/icons-material/CloudOff';
import SyncProblemIcon from '@mui/icons-material/SyncProblem';
import { Alert, Box, Button } from '@mui/material';
import { useShellNetworkStore } from './shellNetworkStore';
import { formatTime } from '../../shared/utils/format';

export function NetworkStatusBanner() {
  const isOnline = useShellNetworkStore((state) => state.isOnline);
  const apiReachable = useShellNetworkStore((state) => state.apiReachable);
  const lastApiSuccessAt = useShellNetworkStore((state) => state.lastApiSuccessAt);

  if (isOnline && apiReachable) {
    return null;
  }

  const description = !isOnline
    ? 'This device is offline. The workspace may show stale data until connectivity returns.'
    : `The API is not responding${lastApiSuccessAt ? `; last successful response was ${formatTime(lastApiSuccessAt)}.` : '.'}`;

  return (
    <Box sx={{ px: { xs: 2, lg: 4 }, pt: 2 }}>
      <Alert
        severity={!isOnline ? 'warning' : 'error'}
        icon={!isOnline ? <CloudOffIcon /> : <SyncProblemIcon />}
        action={
          !isOnline ? null : (
            <Button color="inherit" size="small" onClick={() => window.location.reload()}>
              Retry
            </Button>
          )
        }
        sx={{ borderRadius: 3 }}
      >
        {description}
      </Alert>
    </Box>
  );
}