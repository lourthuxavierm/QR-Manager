import { createTheme } from '@mui/material/styles';
import { getPalette } from './palette';
import type { ColorMode } from './palette';
import { typography } from './typography';

export function createAppTheme(mode: ColorMode = 'light') {
  return createTheme({
  palette: getPalette(mode),
  typography,
  shape: { borderRadius: 8 },
  spacing: 8,
  components: {
    MuiButton: {
      styleOverrides: {
        root: { borderRadius: 8, textTransform: 'none', fontWeight: 600 },
        sizeMedium: { padding: '8px 20px' },
      },
    },
    MuiCard: {
      styleOverrides: {
        root: { borderRadius: 12, boxShadow: '0 1px 2px rgba(16,24,40,0.05)', border: `1px solid ${mode === 'dark' ? '#253041' : '#E3E8F1'}` },
      },
    },
    MuiTableHead: {
      styleOverrides: {
        root: {
          '& .MuiTableCell-root': {
            backgroundColor: mode === 'dark' ? '#1C2430' : '#F6F8FC',
            fontWeight: 600,
            fontSize: '0.75rem',
            textTransform: 'uppercase',
            letterSpacing: '0.05em',
            color: mode === 'dark' ? '#B0BAC9' : '#616161',
          },
        },
      },
    },
    MuiChip: {
      styleOverrides: { root: { fontWeight: 600, borderRadius: 6 } },
    },
    MuiTextField: {
      defaultProps: { size: 'small', variant: 'outlined' },
    },
    MuiPaper: {
      styleOverrides: {
        root: { backgroundImage: 'none' },
      },
    },
    MuiAppBar: {
      styleOverrides: {
        root: { boxShadow: '0 1px 2px rgba(16,24,40,0.06)' },
      },
    },
  },
});
}

export const theme = createAppTheme('light');
