import { Box, CircularProgress } from '@mui/material';

interface Props { size?: number; fullPage?: boolean; }

export function LoadingSpinner({ size = 40, fullPage = false }: Props) {
  return (
    <Box sx={{
      display: 'flex', justifyContent: 'center', alignItems: 'center',
      ...(fullPage ? { minHeight: '100vh' } : { py: 6 }),
    }}>
      <CircularProgress size={size} />
    </Box>
  );
}
