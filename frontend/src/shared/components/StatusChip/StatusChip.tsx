import { Chip } from '@mui/material';
import type { ChipProps } from '@mui/material';
import { humanize } from '../../utils/format';

const COLORS: Record<string, ChipProps['color']> = {
  active: 'success', completed: 'success', paid: 'success', succeeded: 'success',
  paused: 'warning', issued: 'warning', pending: 'warning', past_due: 'warning', suspended: 'warning', refunded: 'info', partially_refunded: 'info', open: 'warning', running: 'info',
  blocked: 'error', failed: 'error', overdue: 'error', expired: 'error', actioned: 'error',
};

export function StatusChip({ status, label }: { status: string; label?: string }) {
  return <Chip label={label ?? humanize(status)} color={COLORS[status] ?? 'default'} size="small" variant="outlined" />;
}
