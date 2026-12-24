import {
  Box, Button, CircularProgress, Divider, Drawer, IconButton, Typography,
} from '@mui/material';
import CloseIcon from '@mui/icons-material/Close';
import type { ReactNode } from 'react';

interface Props {
  open: boolean;
  onClose: () => void;
  title: string;
  onSubmit: () => void | Promise<void>;
  isLoading?: boolean;
  submitLabel?: string;
  width?: number;
  /** Skip the browser's own `required`/`min` checks, for forms that validate themselves. */
  noValidate?: boolean;
  /** Keeps the submit button disabled, e.g. until the form is dirty. */
  submitDisabled?: boolean;
  children: ReactNode;
}

export function FormDrawer({
  open, onClose, title, onSubmit, isLoading = false,
  submitLabel = 'Save', width = 480, noValidate, submitDisabled = false, children,
}: Props) {
  return (
    <Drawer anchor="right" open={open} onClose={onClose}
      slotProps={{ paper: { sx: { width, maxWidth: '100%', display: 'flex', flexDirection: 'column' } } }}
    >
      <Box sx={{ px: 3, py: 2, display: 'flex', alignItems: 'center', justifyContent: 'space-between', flexShrink: 0 }}>
        <Typography variant="h6">{title}</Typography>
        <IconButton onClick={onClose} size="small"><CloseIcon /></IconButton>
      </Box>
      <Divider />
      <Box
        component="form"
        noValidate={noValidate}
        onSubmit={(e: React.FormEvent) => { e.preventDefault(); onSubmit(); }}
        sx={{ display: 'flex', flexDirection: 'column', flex: 1, overflow: 'hidden' }}
      >
        <Box sx={{ flex: 1, overflowY: 'auto', px: 3, py: 2 }}>
          {children}
        </Box>
        <Divider />
        <Box sx={{ px: 3, py: 2, display: 'flex', gap: 2, justifyContent: 'flex-end', flexShrink: 0 }}>
          <Button variant="outlined" onClick={onClose} disabled={isLoading}>Cancel</Button>
          <Button
            type="submit" variant="contained" disabled={isLoading || submitDisabled}
            startIcon={isLoading ? <CircularProgress size={16} color="inherit" /> : undefined}
          >
            {submitLabel}
          </Button>
        </Box>
      </Box>
    </Drawer>
  );
}
