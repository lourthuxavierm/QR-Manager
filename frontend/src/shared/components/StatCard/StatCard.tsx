import type { ReactNode } from 'react';
import { Box, Card, CardContent, Grid, Skeleton, Typography } from '@mui/material';
import TrendingUpIcon from '@mui/icons-material/TrendingUp';
import TrendingDownIcon from '@mui/icons-material/TrendingDown';

export interface StatCardProps {
  title: string;
  value: ReactNode;
  icon?: ReactNode;
  /** Icon colour and its circle background. */
  color?: string;
  background?: string;
  /** Change against the comparison period, e.g. "12.5%". Omit when there is no real figure. */
  trend?: string;
  trendDown?: boolean;
  trendLabel?: string;
  /** Short line under the value when there is no trend. */
  caption?: ReactNode;
  loading?: boolean;
  /** `large` for headline dashboards, `compact` for report summaries. */
  size?: 'compact' | 'large';
}

/** One KPI tile: label, value, optional icon and trend. */
export function StatCard({
  title, value, icon, color = 'primary.main', background = 'action.hover',
  trend, trendDown = false, trendLabel = 'vs previous period', caption, loading = false, size = 'large',
}: StatCardProps) {
  const large = size === 'large';
  // Same fixed line box for the skeleton and the loaded value so the tile never changes height when data arrives.
  const valueLineHeight = large ? 27 : 24;
  return (
    <Card variant="outlined" sx={{ height: '100%', borderRadius: 2 }}>
      <CardContent sx={{ display: 'flex', alignItems: large ? 'center' : 'flex-start', gap: 1.75, p: large ? '18px !important' : '16px !important' }}>
        {icon && (
          <Box aria-hidden sx={{ width: large ? 48 : 36, height: large ? 48 : 36, borderRadius: '50%', display: 'grid', placeItems: 'center', flexShrink: 0, color, bgcolor: background }}>
            {icon}
          </Box>
        )}
        <Box sx={{ minWidth: 0 }}>
          <Typography variant="body2" color="textSecondary">{title}</Typography>
          {loading
            ? <Skeleton data-testid="stat-card-value-skeleton" width={120} variant="rounded" sx={{ mt: 0.25, height: valueLineHeight, transform: 'none' }} />
            : <Typography data-testid="stat-card-value" variant={large ? 'h5' : 'h6'} noWrap sx={{ mt: 0.25, fontWeight: large ? 750 : 600, height: valueLineHeight, lineHeight: `${valueLineHeight}px` }}>{value}</Typography>}
          {trend && (
            <Box sx={{ mt: 0.5, display: 'flex', alignItems: 'center', gap: 0.4, color: trendDown ? 'error.main' : 'success.main' }}>
              {trendDown ? <TrendingDownIcon sx={{ fontSize: 15 }} /> : <TrendingUpIcon sx={{ fontSize: 15 }} />}
              <Typography variant="caption" sx={{ fontWeight: 700 }}>{trend}</Typography>
              <Typography variant="caption" color="textSecondary">{trendLabel}</Typography>
            </Box>
          )}
          {!trend && caption && <Typography variant="caption" color="textSecondary">{caption}</Typography>}
        </Box>
      </CardContent>
    </Card>
  );
}

/** Responsive row of KPI tiles. */
export function KpiRow({ items, columns = 4, sx }: { items: StatCardProps[]; columns?: 3 | 4 | 5; sx?: object }) {
  const xl = columns === 5 ? 12 / 5 : 12 / columns;
  return (
    <Grid container spacing={1.5} sx={{ mb: 2.5, ...sx }}>
      {items.map((item) => (
        <Grid key={item.title} size={{ xs: 12, sm: 6, md: columns === 3 ? 4 : 6, xl }}>
          <StatCard {...item} />
        </Grid>
      ))}
    </Grid>
  );
}
