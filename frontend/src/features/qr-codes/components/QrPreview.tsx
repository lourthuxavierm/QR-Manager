import { Box } from '@mui/material';
import { useMemo } from 'react';
import { encodeMatrix, renderSvg } from '../qrRenderer';
import type { QrDesign } from '../types';

export function useQrSvg(text: string, design: QrDesign): string {
  const hasLogo = !!design.logo;
  const matrix = useMemo(() => encodeMatrix(text, hasLogo), [text, hasLogo]);
  return useMemo(() => renderSvg(matrix, design), [matrix, design]);
}

/** Drawn as an image, so nothing inside the SVG can run or load anything. */
export function QrImage({ svg, alt, size = 260 }: { svg: string; alt: string; size?: number }) {
  return (
    <Box component="img" src={`data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`} alt={alt}
      sx={{ display: 'block', width: '100%', maxWidth: size, mx: 'auto', border: '1px solid', borderColor: 'divider', borderRadius: 1 }} />
  );
}
