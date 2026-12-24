'use client';

import NavigateNextIcon from '@mui/icons-material/NavigateNext';
import { Box, Breadcrumbs, Link, Typography } from '@mui/material';
import NextLink from 'next/link';
import type { ReactNode } from 'react';

interface Props {
  title: string;
  description?: ReactNode;
  /** Buttons on the right; the primary one last. */
  actions?: ReactNode;
  /** Parent pages, for detail screens. */
  parents?: { label: string; href: string }[];
}

export function PageHeader({ title, description, actions, parents }: Props) {
  return (
    <Box component="header" sx={{ mb: { xs: 2, md: 3 } }}>
      {parents?.length ? (
        <Breadcrumbs aria-label="Breadcrumb" separator={<NavigateNextIcon sx={{ fontSize: 16 }} />} sx={{ mb: 1, '& .MuiBreadcrumbs-li': { fontSize: '0.8125rem' } }}>
          {parents.map((p) => <Link key={p.href} component={NextLink} href={p.href} underline="hover" color="textSecondary">{p.label}</Link>)}
          <Typography color="textPrimary" noWrap sx={{ fontSize: 'inherit', fontWeight: 500, maxWidth: 260 }} aria-current="page">{title}</Typography>
        </Breadcrumbs>
      ) : null}
      <Box sx={{ display: 'flex', alignItems: { xs: 'flex-start', sm: 'center' }, justifyContent: 'space-between', gap: 2, flexDirection: { xs: 'column', sm: 'row' } }}>
        <Box sx={{ minWidth: 0 }}>
          <Typography component="h1" sx={{ fontSize: { xs: '1.375rem', md: '1.625rem' }, fontWeight: 700, lineHeight: 1.25, overflowWrap: 'anywhere' }}>{title}</Typography>
          {description ? <Typography variant="body2" color="textSecondary" component="div" sx={{ mt: 0.5 }}>{description}</Typography> : null}
        </Box>
        {actions ? <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, flexWrap: 'wrap', flexShrink: 0 }}>{actions}</Box> : null}
      </Box>
    </Box>
  );
}
