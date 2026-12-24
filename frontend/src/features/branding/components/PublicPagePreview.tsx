import { Box, Paper, Typography } from '@mui/material';
import type { Brand } from '../api';

/** The page of a paused code, drawn like PublicPage in the API. Fixed colours: visitors see it in light mode only. */
export function PublicPagePreview({ brand }: { brand: Brand }) {
  const link = { color: brand.accentColor, textDecoration: 'underline', m: 0, mt: 2 };
  return (
    <Paper variant="outlined" component="aside" aria-label="Preview of a public page" sx={{ p: 2, borderRadius: 2, bgcolor: '#F3F6FB', color: '#1b2430' }}>
      <Box sx={{ bgcolor: '#fff', border: '1px solid #E3E8F1', borderRadius: '12px', p: 3 }}>
        <Box sx={{ display: 'flex', gap: 1.25, alignItems: 'center', mb: 2.5, minWidth: 0 }}>
          {brand.logo ? <Box component="img" src={brand.logo} alt="" sx={{ height: 36, maxWidth: 140, objectFit: 'contain' }} /> : null}
          <Typography component="b" sx={{ fontWeight: 700, overflowWrap: 'anywhere' }}>{brand.name || 'Your brand'}</Typography>
        </Box>
        <Typography component="p" sx={{ fontSize: 22, fontWeight: 700, mb: 1 }}>This QR code is paused</Typography>
        <Typography component="p">Its owner has paused it for now. Try again later.</Typography>
        <Box component="span" sx={{ display: 'inline-block', mt: 2, px: 2.25, py: 1.25, borderRadius: '8px', bgcolor: brand.accentColor, color: '#fff' }}>Button</Box>
        {brand.supportUrl ? <Typography component="p" sx={link}>Contact {brand.name || 'your brand'}</Typography> : null}
        <Typography component="p" sx={link}>Report a problem with this link</Typography>
      </Box>
    </Paper>
  );
}
