'use client';

import { Alert, Box, Button, Typography } from '@mui/material';
import type { ReactNode } from 'react';
import { getErrorMessage } from '../../core/api';

interface Props {
  title: string;
  description?: ReactNode;
  error?: unknown;
  submitLabel: string;
  busy: boolean;
  onSubmit: () => void;
  children: ReactNode;
  footer?: ReactNode;
}

export function AuthForm({ title, description, error, submitLabel, busy, onSubmit, children, footer }: Props) {
  return (
    <Box component="form" onSubmit={(e) => { e.preventDefault(); onSubmit(); }} sx={{ display: 'grid', gap: 2 }}>
      <Box sx={{ mb: 0.5 }}>
        <Typography variant="h3" component="h1">{title}</Typography>
        {description ? <Typography color="textSecondary" sx={{ mt: 0.5 }}>{description}</Typography> : null}
      </Box>
      {error ? <Alert severity="error">{getErrorMessage(error)}</Alert> : null}
      {children}
      <Button type="submit" variant="contained" size="large" disabled={busy}>{busy ? 'Please wait…' : submitLabel}</Button>
      {footer ? <Typography variant="body2" component="div" sx={{ textAlign: 'center' }}>{footer}</Typography> : null}
    </Box>
  );
}

/** A finished step or a link that doesn't work. */
export function AuthMessage({ title, children }: { title: string; children: ReactNode }) {
  return <Box><Typography variant="h3" component="h1" sx={{ mb: 1 }}>{title}</Typography><Typography component="div" color="textSecondary">{children}</Typography></Box>;
}
