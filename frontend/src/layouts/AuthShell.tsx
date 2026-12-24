'use client';

import { Box, Paper } from '@mui/material';
import { Suspense } from 'react';
import type { ReactNode } from 'react';
import { BrandMark } from '../shared/components/BrandMark/BrandMark';
import { LoadingSpinner } from '../shared/components/LoadingSpinner/LoadingSpinner';

/** The centered card of every public screen. */
export function AuthShell({ children }: { children: ReactNode }) {
  return (
    <Box component="main" sx={{ minHeight: '100dvh', display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', bgcolor: 'background.default', py: 4, px: 2 }}>
      <Box sx={{ mb: 3 }}><BrandMark /></Box>
      <Paper variant="outlined" sx={{ width: '100%', maxWidth: 440, p: { xs: 3, sm: 4 }, borderRadius: 2 }}><Suspense fallback={<LoadingSpinner />}>{children}</Suspense></Paper>
    </Box>
  );
}
