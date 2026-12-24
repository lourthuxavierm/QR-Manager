import { Box, Paper, Typography } from '@mui/material';
import { formatNumber } from '../../../shared/utils/format';
import type { CategoryScans } from '../api';

/** Share of scans per category, largest first. Every bar carries its name and value. */
export function CategoryBars({ title, data }: { title: string; data: CategoryScans[] }) {
  const total = data.reduce((sum, d) => sum + d.scans, 0);
  return (
    <Paper variant="outlined" component="section" sx={{ p: 2.5, borderRadius: 2 }}>
      <Typography variant="h6" component="h3" sx={{ mb: 1.5 }}>{title}</Typography>
      {total === 0 ? <Typography variant="body2" color="textSecondary">No scans in this period.</Typography> : (
        <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0, display: 'grid', gap: 1.5 }}>
          {data.map((d) => (
            <Box component="li" key={d.name}>
              <Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 2, mb: 0.5 }}>
                <Typography variant="body2" noWrap>{d.name}</Typography>
                <Typography variant="body2" sx={{ whiteSpace: 'nowrap' }}>{formatNumber(d.scans)} <Box component="span" sx={{ color: 'text.secondary' }}>({Math.round((d.scans / total) * 100)}%)</Box></Typography>
              </Box>
              <Box aria-hidden sx={{ height: 8, borderRadius: 1, bgcolor: 'action.hover' }}>
                <Box sx={{ width: `${(d.scans / data[0].scans) * 100}%`, height: '100%', borderRadius: 1, bgcolor: 'primary.main' }} />
              </Box>
            </Box>
          ))}
        </Box>
      )}
    </Paper>
  );
}
