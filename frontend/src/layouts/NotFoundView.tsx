'use client';

import { Button } from '@mui/material';
import NextLink from 'next/link';
import { AuthMessage } from '../features/auth/AuthForm';
import { AuthShell } from './AuthShell';

export function NotFoundView() {
  return <AuthShell><AuthMessage title="Page not found">The address may be wrong or the page may have moved.</AuthMessage><Button component={NextLink} href="/" variant="contained" sx={{ mt: 3 }}>Go to the dashboard</Button></AuthShell>;
}
