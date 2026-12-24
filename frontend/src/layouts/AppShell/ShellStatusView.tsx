import type { ReactNode } from 'react';
import { Box, Paper, Typography } from '@mui/material';

interface Props {
  eyebrow?: string;
  title: string;
  description: string;
  icon?: ReactNode;
  actions?: ReactNode;
}

export function ShellStatusView({ eyebrow, title, description, icon, actions }: Props) {
  return (
    <Box sx={{ display: 'grid', placeItems: 'center', minHeight: 'calc(100vh - 160px)', px: { xs: 2, lg: 4 } }}>
      <Paper
        elevation={0}
        sx={{
          width: '100%',
          maxWidth: 760,
          borderRadius: 4,
          px: { xs: 3, md: 5 },
          py: { xs: 4, md: 5 },
          border: '1px solid',
          borderColor: 'divider',
          bgcolor: 'background.paper',
        }}
      >
        <Box sx={{ display: 'flex', flexDirection: 'column', alignItems: 'flex-start', gap: 2.5 }}>
          {icon}
          {eyebrow ? (
            <Typography variant="overline" color="textSecondary" sx={{ letterSpacing: '0.14em' }}>
              {eyebrow}
            </Typography>
          ) : null}
          <Typography variant="h4" sx={{ fontWeight: 800, letterSpacing: '-0.03em' }}>
            {title}
          </Typography>
          <Typography variant="body1" color="textSecondary" sx={{ maxWidth: 640, lineHeight: 1.7 }}>
            {description}
          </Typography>
          {actions}
        </Box>
      </Paper>
    </Box>
  );
}