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

/** With `brand`, the organization's own name and logo instead of ours. */
export function BrandMark({ onDark = false, brand }: { onDark?: boolean; brand?: { name: string; logo: string | null } | null }) {
  return (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.25, minWidth: 0 }}>
      {brand ? (brand.logo ? <Box component="img" src={brand.logo} alt="" sx={{ height: 34, maxWidth: 72, objectFit: 'contain', borderRadius: 1, p: 0.25, bgcolor: '#FFFFFF', flexShrink: 0 }} /> : null) : <BrandIcon />}
      <Typography component="span" noWrap sx={{ fontWeight: 700, fontSize: '1.0625rem', color: onDark ? '#FFFFFF' : 'text.primary' }} title={brand?.name}>{brand?.name ?? 'QR Manager'}</Typography>
    </Box>
  );
}
