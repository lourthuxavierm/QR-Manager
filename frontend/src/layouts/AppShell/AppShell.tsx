'use client';

import { Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogContentText, DialogTitle, Snackbar } from '@mui/material';
import { usePathname, useRouter } from 'next/navigation';
import { useEffect } from 'react';
import type { ReactNode } from 'react';
import { useAuthStore } from '../../core/auth';
import { useSessionStore } from '../../core/auth/sessionStore';
import { RequiredTwoStep } from '../../features/account/components/RequiredTwoStep';
import { EmptyState } from '../../shared/components/EmptyState/EmptyState';
import { activeItem, canOpen, visibleNavigation } from '../navigation';
import { AppErrorBoundary } from './AppErrorBoundary';
import { NetworkStatusBanner } from './NetworkStatusBanner';
import { useShellNetworkStore } from './shellNetworkStore';
import { useShellNotificationsStore } from './shellNotificationsStore';
import { Sidebar } from './Sidebar';
import { Topbar } from './Topbar';

/** Sidebar, top bar and page area of every signed-in screen. A page the person may not open shows why instead of failing. */
export function AppShell({ children }: { children: ReactNode }) {
  const pathname = usePathname();
  const router = useRouter();
  const permissions = useAuthStore((s) => s.permissionSet);
  const isPlatformAdmin = useAuthStore((s) => !!s.user?.isPlatformAdmin);
  const mustSetUp = useAuthStore((s) => !!s.user?.twoStepRequired) && pathname !== '/account';
  const setOnlineStatus = useShellNetworkStore((s) => s.setOnlineStatus);
  const viewer = { permissions, isPlatformAdmin };
  const item = activeItem(pathname);
  const allowed = !item || canOpen(item, viewer);
  const firstPage = visibleNavigation(viewer)[0]?.items[0];

  useEffect(() => {
    const update = () => setOnlineStatus(navigator.onLine);
    window.addEventListener('online', update);
    window.addEventListener('offline', update);
    return () => {
      window.removeEventListener('online', update);
      window.removeEventListener('offline', update);
    };
  }, [setOnlineStatus]);

  return (
    <Box sx={{ display: 'flex', height: '100dvh', overflow: 'hidden', bgcolor: 'background.default', color: 'text.primary' }}>
      <Sidebar />
      <Box sx={{ flexGrow: 1, display: 'flex', flexDirection: 'column', minWidth: 0 }}>
        <Topbar />
        <Box component="main" sx={{ flexGrow: 1, minHeight: 0, overflowY: 'auto', overflowX: 'hidden' }}>
          <NetworkStatusBanner />
          <Box sx={{ px: { xs: 2, md: 3 }, py: { xs: 2, md: 3 }, maxWidth: 1440, mx: 'auto' }}>
            {mustSetUp ? <RequiredTwoStep /> : allowed
              ? <AppErrorBoundary key={pathname} scope="page">{children}</AppErrorBoundary>
              : <EmptyState title="You don’t have access to this page" description="Your role doesn’t include it. Ask an administrator if you need it." action={firstPage ? { label: `Go to ${firstPage.label}`, onClick: () => router.push(firstPage.href) } : undefined} />}
          </Box>
        </Box>
      </Box>
      <Toasts />
      <SessionExpiredDialog />
    </Box>
  );
}

function Toasts() {
  const current = useShellNotificationsStore((s) => s.queue[0]);
  const dismiss = useShellNotificationsStore((s) => s.dismiss);
  if (!current) return null;
  // Above the buttons at the bottom of a form, so a message never covers "Save".
  return (
    <Snackbar key={current.id} open autoHideDuration={5000} onClose={(_, reason) => reason !== 'clickaway' && dismiss(current.id)} anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }} sx={{ bottom: { xs: 88, sm: 88 } }}>
      <Alert severity={current.severity} variant="filled" onClose={() => dismiss(current.id)}>{current.message}</Alert>
    </Snackbar>
  );
}

function SessionExpiredDialog() {
  const { expired, reset } = useSessionStore();
  const clear = useAuthStore((s) => s.clear);
  return (
    <Dialog open={expired} aria-labelledby="session-expired" maxWidth="xs" fullWidth>
      <DialogTitle id="session-expired">Session expired</DialogTitle>
      <DialogContent><DialogContentText>Sign in again to continue. Changes you have not saved may be lost.</DialogContentText></DialogContent>
      <DialogActions><Button variant="contained" autoFocus onClick={() => { reset(); clear(); }}>Sign in again</Button></DialogActions>
    </Dialog>
  );
}
