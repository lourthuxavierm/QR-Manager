'use client';

import { CssBaseline, ThemeProvider as MuiThemeProvider } from '@mui/material';
import { AppRouterCacheProvider } from '@mui/material-nextjs/v16-appRouter';
import { QueryClient, QueryClientProvider, isServer } from '@tanstack/react-query';
import { useMemo, useState } from 'react';
import type { ReactNode } from 'react';
import { queryClient as browserClient } from '../core/api/queryClient';
import { createAppTheme } from '../theme';
import { useResolvedColorMode } from '../theme/colorModeStore';

export function AppProviders({ children }: { children: ReactNode }) {
  // Server: a new client per render, never shared between visitors. Browser: the one that signing out clears.
  const [client] = useState(() => (isServer ? new QueryClient() : browserClient));
  const mode = useResolvedColorMode();
  const theme = useMemo(() => createAppTheme(mode), [mode]);
  return (
    <AppRouterCacheProvider options={{ key: 'mui' }}>
      <MuiThemeProvider theme={theme}>
        <CssBaseline />
        <QueryClientProvider client={client}>{children}</QueryClientProvider>
      </MuiThemeProvider>
    </AppRouterCacheProvider>
  );
}
