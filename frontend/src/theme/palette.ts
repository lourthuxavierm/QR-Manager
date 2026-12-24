/** Light palette. `getPalette('dark')` reuses the brand colours with dark surfaces. */
export const palette = {
  primary: {
    main: '#1677FF',
    light: '#4096FF',
    dark: '#0A3D91',
    contrastText: '#FFFFFF',
  },
  secondary: {
    main: '#FF8A00',
    light: '#FFA940',
    dark: '#C25E00',
    contrastText: '#1F1300',
  },
  success: { main: '#2E7D32', light: '#4CAF50', dark: '#1B5E20' },
  warning: { main: '#ED6C02', light: '#FF9800', dark: '#E65100' },
  error:   { main: '#D32F2F', light: '#EF5350', dark: '#C62828' },
  info:    { main: '#0288D1', light: '#03A9F4', dark: '#01579B' },
  grey: {
    50: '#FAFAFA',
    100: '#F5F5F5',
    200: '#EEEEEE',
    300: '#E0E0E0',
    400: '#BDBDBD',
    500: '#9E9E9E',
    600: '#757575',
    700: '#616161',
    800: '#424242',
    900: '#212121',
  },
  background: {
    default: '#F3F6FB',
    paper: '#FFFFFF',
  },
} as const;

export type ColorMode = 'light' | 'dark';

export function getPalette(mode: ColorMode) {
  if (mode === 'light') return { mode, ...palette };
  return {
    ...palette,
    mode,
    primary: { ...palette.primary, main: '#4096FF', light: '#69B1FF', dark: '#1677FF', contrastText: '#0B1220' },
    background: { default: '#0F141A', paper: '#161C24' },
  };
}
