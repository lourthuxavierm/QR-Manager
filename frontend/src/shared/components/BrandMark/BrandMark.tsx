import { Box, Typography } from '@mui/material';

/** Three finder squares and one module: a QR code's corner pattern. */
export function BrandIcon({ size = 34 }: { size?: number }) {
  return (
    <Box component="svg" aria-hidden viewBox="0 0 34 34" sx={{ width: size, height: size, flexShrink: 0, display: 'block' }}>
      <rect width="34" height="34" rx="8" fill="#1677FF" />
      <g fill="none" stroke="#fff" strokeWidth="2.4"><rect x="8" y="8" width="7" height="7" rx="1.6" /><rect x="19" y="8" width="7" height="7" rx="1.6" /><rect x="8" y="19" width="7" height="7" rx="1.6" /></g>
      <rect x="18.6" y="18.6" width="7.8" height="7.8" rx="1.8" fill="#FF8A00" />
    </Box>
  );
}

export function BrandMark({ onDark = false }: { onDark?: boolean }) {
  return (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.25, minWidth: 0 }}>
      <BrandIcon />
      <Typography component="span" noWrap sx={{ fontWeight: 700, fontSize: '1.0625rem', color: onDark ? '#FFFFFF' : 'text.primary' }}>QR Manager</Typography>
    </Box>
  );
}
