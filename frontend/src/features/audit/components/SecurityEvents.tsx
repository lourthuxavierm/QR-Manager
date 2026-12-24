import { Box, Typography } from '@mui/material';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import { usePagination } from '../../../shared/hooks/usePagination';
import { formatDateTime } from '../../../shared/utils/format';
import { describeSecurityEvent, useSecurityEvents } from '../api';
import type { SecurityEvent } from '../api';

const LEVELS: Record<SecurityEvent['severity'], { status: string; label: string }> = {
  info: { status: 'info', label: 'Normal' }, low: { status: 'info', label: 'Low' }, medium: { status: 'pending', label: 'Medium' }, high: { status: 'failed', label: 'High' }, critical: { status: 'failed', label: 'Critical' },
};

export function SecurityEvents() {
  const paging = usePagination();
  const { data, isLoading, error, refetch } = useSecurityEvents({ pageNumber: paging.page + 1, pageSize: paging.pageSize });
  return (
    <>
      <Typography variant="body2" color="textSecondary" sx={{ mb: 2 }}>Sign-ins, password changes and refused API keys of your organization, kept for a year. The address is left out when an event can’t be tied to this organization alone.</Typography>
      <DataTable rows={data?.items ?? []} loading={isLoading} error={error} onRetry={() => void refetch()} getRowKey={(e) => e.id} exportFileName="security-events" emptyTitle="No security events" emptyDescription="Sign-ins appear here."
        totalCount={data?.totalCount} page={paging.page} pageSize={paging.pageSize} onPageChange={paging.handlePageChange} onPageSizeChange={paging.handlePageSizeChange}
        columns={[
          { id: 'time', label: 'Time', exportValue: (e) => e.occurredAt, render: (e) => <Box sx={{ whiteSpace: 'nowrap' }}>{formatDateTime(e.occurredAt)}</Box> },
          { id: 'event', label: 'Event', exportValue: describeSecurityEvent, render: (e) => <Box sx={{ minWidth: 140 }}>{describeSecurityEvent(e)}</Box> },
          { id: 'severity', label: 'Importance', exportValue: (e) => LEVELS[e.severity].label, render: (e) => <StatusChip {...LEVELS[e.severity]} /> },
          { id: 'who', label: 'Who', render: (e) => e.personName ?? (e.apiKeyName ? `API key ${e.apiKeyName}` : '—') },
          { id: 'ip', label: 'IP address', render: (e) => e.ipAddress ?? '—' },
          { id: 'browser', label: 'Browser', render: (e) => e.userAgent ?? '—' },
        ]} />
    </>
  );
}
