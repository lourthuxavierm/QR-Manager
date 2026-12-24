'use client';

import AddIcon from '@mui/icons-material/Add';
import CheckIcon from '@mui/icons-material/Check';
import KeyboardArrowDownIcon from '@mui/icons-material/KeyboardArrowDown';
import MenuIcon from '@mui/icons-material/Menu';
import { AppBar, Avatar, Box, Button, Divider, IconButton, ListItemIcon, ListItemText, Menu, MenuItem, ToggleButton, ToggleButtonGroup, Toolbar, Typography } from '@mui/material';
import NextLink from 'next/link';
import { usePathname, useRouter } from 'next/navigation';
import { useState } from 'react';
import { api, getErrorMessage } from '../../core/api';
import type { SessionResponse } from '../../core/api';
import { useAuthStore, usePermission } from '../../core/auth';
import { signOut, startSession } from '../../core/auth/session';
import { useNotify } from '../../shared/hooks/useNotify';
import { useColorModeStore } from '../../theme/colorModeStore';
import type { ColorModePreference } from '../../theme/colorModeStore';
import { shellTokens } from '../../theme/shellTokens';
import { useShellStore } from './shellStore';

export function Topbar() {
  const router = useRouter();
  const pathname = usePathname();
  const notify = useNotify();
  const user = useAuthStore((s) => s.user);
  const canCreate = usePermission('qr.create');
  const setMobileNavOpen = useShellStore((s) => s.setMobileNavOpen);
  const { preference, setPreference } = useColorModeStore();
  const [accountAnchor, setAccountAnchor] = useState<HTMLElement | null>(null);
  const [orgAnchor, setOrgAnchor] = useState<HTMLElement | null>(null);
  if (!user) return null;

  const initials = user.name.split(/\s+/).map((w) => w[0]).slice(0, 2).join('').toUpperCase();
  const switchTo = async (organizationId: number) => {
    setOrgAnchor(null);
    if (organizationId === user.organizationId) return;
    try {
      startSession(await api.post<SessionResponse>('/auth/switch-organization', { organizationId }));
      router.push('/');
    } catch (error) {
      notify.error(getErrorMessage(error));
    }
  };

  return (
    <AppBar position="static" color="inherit" elevation={0} component="header" sx={{ flexShrink: 0, bgcolor: 'background.paper', borderBottom: '1px solid', borderColor: 'divider' }}>
      <Toolbar sx={{ minHeight: `${shellTokens.dimensions.headerHeight}px !important`, px: { xs: 1, md: 2.5 }, gap: { xs: 0.75, md: 1.5 } }}>
        <IconButton aria-label="Open navigation" onClick={() => setMobileNavOpen(true)} sx={{ display: { lg: 'none' } }}><MenuIcon /></IconButton>
        {user.organizations.length > 1 ? (
          <Button color="inherit" aria-label="Switch organization" aria-haspopup="menu" endIcon={<KeyboardArrowDownIcon />} onClick={(e) => setOrgAnchor(e.currentTarget)} sx={{ minWidth: 0 }}>
            <Typography component="span" noWrap sx={{ fontWeight: 600, maxWidth: { xs: 140, sm: 280 } }}>{user.organizationName}</Typography>
          </Button>
        ) : <Typography noWrap sx={{ fontWeight: 600, px: 1, minWidth: 0 }}>{user.organizationName}</Typography>}
        <Box sx={{ flexGrow: 1 }} />
        {canCreate && pathname !== '/qr-codes/new' ? (
          <Button variant="contained" component={NextLink} href="/qr-codes/new" aria-label="Create QR code" sx={{ boxShadow: 'none', whiteSpace: 'nowrap', minWidth: 0, px: { xs: 1.25, sm: 2 } }}>
            <AddIcon fontSize="small" /><Box component="span" sx={{ display: { xs: 'none', sm: 'inline' }, ml: 0.75 }}>Create QR code</Box>
          </Button>
        ) : null}
        <Button aria-label="Account menu" aria-haspopup="menu" color="inherit" onClick={(e) => setAccountAnchor(e.currentTarget)} sx={{ minWidth: 0, borderRadius: 999, px: 0.5, gap: 1 }}>
          <Avatar sx={{ width: 36, height: 36, bgcolor: 'primary.dark', color: '#fff', fontSize: '0.875rem', fontWeight: 700 }}>{initials}</Avatar>
          <KeyboardArrowDownIcon fontSize="small" sx={{ display: { xs: 'none', sm: 'block' }, color: 'text.secondary' }} />
        </Button>
      </Toolbar>

      <Menu anchorEl={orgAnchor} open={!!orgAnchor} onClose={() => setOrgAnchor(null)}>
        {user.organizations.map((o) => (
          <MenuItem key={o.id} selected={o.id === user.organizationId} onClick={() => void switchTo(o.id)}>
            <ListItemIcon>{o.id === user.organizationId ? <CheckIcon fontSize="small" /> : null}</ListItemIcon>
            <ListItemText primary={o.name} secondary={o.isOwner ? 'Owner' : 'Member'} />
          </MenuItem>
        ))}
      </Menu>
      <Menu anchorEl={accountAnchor} open={!!accountAnchor} onClose={() => setAccountAnchor(null)} slotProps={{ paper: { sx: { width: 280 } } }}>
        <Box sx={{ px: 2, py: 1 }}>
          <Typography noWrap sx={{ fontWeight: 600 }}>{user.name}</Typography>
          <Typography variant="body2" color="textSecondary" noWrap>{user.email}</Typography>
        </Box>
        <Box sx={{ px: 2, pb: 1.5 }}>
          <ToggleButtonGroup fullWidth size="small" exclusive aria-label="Colour mode" value={preference} onChange={(_, v: ColorModePreference | null) => v && setPreference(v)}>
            <ToggleButton value="light">Light</ToggleButton><ToggleButton value="dark">Dark</ToggleButton><ToggleButton value="system">System</ToggleButton>
          </ToggleButtonGroup>
        </Box>
        <Divider />
        <MenuItem component={NextLink} href="/account" onClick={() => setAccountAnchor(null)}>My account</MenuItem>
        <MenuItem onClick={() => void signOut()}>Sign out</MenuItem>
      </Menu>
    </AppBar>
  );
}
