'use client';

import CloseIcon from '@mui/icons-material/Close';
import KeyboardDoubleArrowLeftIcon from '@mui/icons-material/KeyboardDoubleArrowLeft';
import KeyboardDoubleArrowRightIcon from '@mui/icons-material/KeyboardDoubleArrowRight';
import { Box, Drawer, IconButton, ListItemButton, ListItemIcon, ListItemText, Tooltip, Typography, useMediaQuery } from '@mui/material';
import { useTheme } from '@mui/material/styles';
import NextLink from 'next/link';
import { usePathname } from 'next/navigation';
import { useMemo } from 'react';
import { useAuthStore } from '../../core/auth';
import { useWorkspace } from '../../features/branding/api';
import { BrandMark } from '../../shared/components/BrandMark/BrandMark';
import { SIDEBAR_COLLAPSED_WIDTH, SIDEBAR_WIDTH, shellTokens } from '../../theme/shellTokens';
import { activeItem, visibleNavigation } from '../navigation';
import { useShellStore } from './shellStore';

const c = shellTokens.colors;

export function Sidebar() {
  const theme = useTheme();
  const brand = useWorkspace().data?.brand;
  const isDesktop = useMediaQuery(theme.breakpoints.up('lg'));
  const pathname = usePathname();
  const permissions = useAuthStore((s) => s.permissionSet);
  const isPlatformAdmin = useAuthStore((s) => !!s.user?.isPlatformAdmin);
  const { sidebarCollapsed, toggleSidebar, mobileNavOpen, setMobileNavOpen } = useShellStore();
  const sections = useMemo(() => visibleNavigation({ permissions, isPlatformAdmin }), [permissions, isPlatformAdmin]);
  const active = activeItem(pathname)?.href;
  const collapsed = isDesktop && sidebarCollapsed;
  const width = collapsed ? SIDEBAR_COLLAPSED_WIDTH : SIDEBAR_WIDTH;
  const toggleLabel = isDesktop ? (collapsed ? 'Expand sidebar' : 'Collapse sidebar') : 'Close navigation';
  const focus = { outline: `2px solid ${c.sidebarFocusRing}`, outlineOffset: -2 };

  return (
    <Drawer
      open={isDesktop || mobileNavOpen}
      onClose={() => setMobileNavOpen(false)}
      variant={isDesktop ? 'permanent' : 'temporary'}
      sx={{
        width: { lg: width }, flexShrink: { lg: 0 },
        '& .MuiDrawer-paper': {
          width: { xs: `min(88vw, ${shellTokens.dimensions.mobileDrawer}px)`, lg: width }, border: 'none', overflowX: 'hidden', color: c.sidebarText,
          background: `linear-gradient(180deg, ${c.sidebarBackground} 0%, ${c.sidebarBackgroundEnd} 100%)`,
          transition: theme.transitions.create('width', { duration: theme.transitions.duration.shorter }),
        },
      }}
    >
      <Box sx={{ minHeight: shellTokens.dimensions.headerHeight, px: collapsed ? 1 : 2, display: 'flex', alignItems: 'center', justifyContent: collapsed ? 'center' : 'space-between', borderBottom: `1px solid ${c.sidebarBorder}`, flexShrink: 0 }}>
        {collapsed ? null : <BrandMark onDark brand={brand} />}
        <Tooltip title={toggleLabel} placement="right">
          <IconButton aria-label={toggleLabel} onClick={isDesktop ? toggleSidebar : () => setMobileNavOpen(false)} sx={{ color: c.sidebarText, '&:hover': { bgcolor: c.sidebarHover }, '&.Mui-focusVisible': focus }}>
            {!isDesktop ? <CloseIcon /> : collapsed ? <KeyboardDoubleArrowRightIcon /> : <KeyboardDoubleArrowLeftIcon />}
          </IconButton>
        </Tooltip>
      </Box>
      <Box component="nav" aria-label="Main navigation" sx={{ flexGrow: 1, minHeight: 0, overflowY: 'auto', py: 1, scrollbarWidth: 'thin', scrollbarColor: 'rgba(255,255,255,0.2) transparent' }}>
        {sections.map((section) => (
          <Box key={section.label || 'top'} component="section" aria-label={section.label || undefined}>
            {section.label && !collapsed ? <Typography component="h2" sx={{ px: 2, pt: 2, pb: 0.75, color: c.sidebarSectionText, fontSize: '0.75rem', fontWeight: 600 }}>{section.label}</Typography> : null}
            {section.label && collapsed ? <Box sx={{ mx: 2, my: 1, borderTop: `1px solid ${c.sidebarBorder}` }} /> : null}
            {section.items.map(({ href, label, icon: Icon }) => (
              <Box key={href} sx={{ px: collapsed ? 1 : 1.25, py: 0.125 }}>
                <Tooltip title={collapsed ? label : ''} placement="right">
                  <ListItemButton
                    component={NextLink} href={href} selected={href === active} aria-current={href === active ? 'page' : undefined} aria-label={collapsed ? label : undefined}
                    onClick={() => setMobileNavOpen(false)}
                    sx={{
                      minHeight: 38, borderRadius: 1, px: collapsed ? 0 : 1.25, justifyContent: collapsed ? 'center' : 'flex-start', color: c.sidebarText,
                      '&:hover': { bgcolor: c.sidebarHover }, '&.Mui-focusVisible': focus,
                      '&.Mui-selected, &.Mui-selected:hover': { bgcolor: c.sidebarSelected, color: c.sidebarSelectedText },
                    }}
                  >
                    <ListItemIcon sx={{ minWidth: collapsed ? 0 : 34, color: 'inherit' }}><Icon sx={{ fontSize: 20 }} /></ListItemIcon>
                    {collapsed ? null : <ListItemText primary={label} slotProps={{ primary: { noWrap: true, sx: { fontSize: '0.875rem', fontWeight: href === active ? 600 : 500 } } }} />}
                  </ListItemButton>
                </Tooltip>
              </Box>
            ))}
          </Box>
        ))}
      </Box>
    </Drawer>
  );
}
