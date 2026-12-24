/** QR Manager brand colours. Shared by the palette and the application shell. */
export const brandColors = {
  navy: '#0A3D91',
  navyDeep: '#08306F',
  primary: '#1677FF',
  accent: '#FF8A00',
  background: '#F3F6FB',
} as const;

export const shellTokens = {
  dimensions: { sidebarExpanded: 256, sidebarCollapsed: 68, mobileDrawer: 304, headerHeight: 64 },
  colors: {
    pageBackground: brandColors.background,
    sidebarBackground: brandColors.navy,
    sidebarBackgroundEnd: brandColors.navyDeep,
    sidebarText: '#E8EEF9',
    sidebarMutedText: '#A9BCDD',
    sidebarSectionText: '#C9D6EE',
    sidebarBorder: 'rgba(255, 255, 255, 0.12)',
    sidebarHover: 'rgba(255, 255, 255, 0.08)',
    sidebarSelected: brandColors.primary,
    sidebarSelectedText: '#FFFFFF',
    headerBackground: '#FFFFFF',
    headerBorder: '#E3E8F1',
    focusRing: 'rgba(22, 119, 255, 0.45)',
    sidebarFocusRing: 'rgba(255, 255, 255, 0.75)',
  },
  shadows: { header: '0 1px 2px rgba(16, 24, 40, 0.06)', card: '0 1px 2px rgba(16, 24, 40, 0.05)' },
} as const;
export const SIDEBAR_WIDTH = shellTokens.dimensions.sidebarExpanded;
export const SIDEBAR_COLLAPSED_WIDTH = shellTokens.dimensions.sidebarCollapsed;
export const SHELL_HEADER_HEIGHT = shellTokens.dimensions.headerHeight;
