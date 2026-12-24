'use client';

import { Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, MenuItem, TextField, Typography, useMediaQuery, useTheme } from '@mui/material';
import { useState } from 'react';
import { DataTable } from '../../shared/components/DataTable/DataTable';
import { RowActions } from '../../shared/components/RowActions/RowActions';
import { StatusChip } from '../../shared/components/StatusChip/StatusChip';
import { usePagination } from '../../shared/hooks/usePagination';
import { useSave } from '../../shared/hooks/useSave';
import { formatDateTime } from '../../shared/utils/format';
import { prettyJson, useDeliveries, webhooksApi } from './api';
import type { Delivery, DeliveryStatus, Webhook } from './api';

const LABELS: Record<DeliveryStatus, string> = { pending: 'Waiting', succeeded: 'Delivered', failed: 'Failed', cancelled: 'Not sent' };
const textBlock = { fontFamily: 'monospace', fontSize: '0.8125rem', whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', maxHeight: 320, overflowY: 'auto', m: 0, mt: 0.5, p: 1.5, bgcolor: 'action.hover', borderRadius: 1 } as const;

/** What was sent to one webhook in the last 30 days, with one delivery opened in the same dialog. */
export function DeliveriesDialog({ webhook, canSend, onClose }: { webhook: Webhook; canSend: boolean; onClose: () => void }) {
  const fullScreen = useMediaQuery(useTheme().breakpoints.down('sm'));
  const paging = usePagination();
  const [status, setStatus] = useState<DeliveryStatus | ''>('');
  const [openId, setOpenId] = useState<number | null>(null);
  const { data, isLoading, error, refetch } = useDeliveries(webhook.id, { pageNumber: paging.page + 1, pageSize: paging.pageSize, status: status || undefined });
  const again = useSave({ save: (d: Delivery) => webhooksApi.sendAgain(webhook.id, d.id), refresh: ['webhook-deliveries'] });
  const open = data?.items.find((d) => d.id === openId);
  const canRepeat = (d: Delivery) => canSend && d.status !== 'pending';
  return (
    <Dialog open fullWidth maxWidth="md" fullScreen={fullScreen} onClose={onClose} aria-labelledby="deliveries-title">
      <DialogTitle id="deliveries-title">{open ? open.eventType : 'Deliveries'}<Typography variant="body2" color="textSecondary" sx={{ overflowWrap: 'anywhere' }}>{webhook.url}</Typography></DialogTitle>
      <DialogContent>
        {open ? <DeliveryDetail delivery={open} /> : (
          <>
            <TextField select size="small" label="Show" value={status} onChange={(e) => { setStatus(e.target.value as DeliveryStatus | ''); paging.reset(); }} sx={{ minWidth: 160, my: 1 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
              <MenuItem value="">Everything</MenuItem>{Object.entries(LABELS).map(([value, label]) => <MenuItem key={value} value={value}>{label}</MenuItem>)}
            </TextField>
            <DataTable rows={data?.items ?? []} loading={isLoading} error={error} onRetry={() => void refetch()} getRowKey={(d) => d.id} exportable={false} emptyTitle="No deliveries" emptyDescription="Events of the last 30 days appear here."
              totalCount={data?.totalCount} page={paging.page} pageSize={paging.pageSize} onPageChange={paging.handlePageChange} onPageSizeChange={paging.handlePageSizeChange}
              columns={[
                { id: 'time', label: 'Time', render: (d) => <Box sx={{ whiteSpace: 'nowrap' }}>{formatDateTime(d.createdAt)}</Box> },
                { id: 'event', label: 'Event', render: (d) => d.eventType },
                { id: 'status', label: 'Status', render: (d) => <StatusChip status={d.status} label={LABELS[d.status]} /> },
                { id: 'answer', label: 'Answer', render: (d) => d.responseStatus ?? (d.attempts > 0 && d.error ? 'None' : '—') },
                { id: 'attempts', label: 'Attempts', align: 'right', render: (d) => d.attempts },
                { id: 'actions', label: 'Actions', align: 'right', render: (d) => <RowActions row={d} actions={[
                  { label: 'View', onClick: (x) => setOpenId(x.id) },
                  { label: 'Send again', hidden: (x) => !canRepeat(x), onClick: (x) => again.mutateAsync(x), successMessage: 'Queued again.' },
                ]} /> },
              ]} />
          </>
        )}
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        {open ? <Button onClick={() => setOpenId(null)}>Back to the list</Button> : null}
        {open && canRepeat(open) ? <Button disabled={again.isPending} onClick={() => again.mutate(open)}>Send again</Button> : null}
        <Button variant="contained" onClick={onClose}>Close</Button>
      </DialogActions>
    </Dialog>
  );
}

function DeliveryDetail({ delivery: d }: { delivery: Delivery }) {
  return (
    <Box sx={{ display: 'grid', gap: 2 }}>
      <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', flexWrap: 'wrap' }}>
        <StatusChip status={d.status} label={LABELS[d.status]} />
        <Typography variant="body2">{d.attempts === 1 ? '1 attempt' : `${d.attempts} attempts`}{d.lastAttemptAt ? `, last ${formatDateTime(d.lastAttemptAt)}` : ''}{d.status === 'pending' && d.nextAttemptAt ? `, next ${formatDateTime(d.nextAttemptAt)}` : ''}</Typography>
      </Box>
      {d.error ? <Typography variant="body2">{d.error}</Typography> : null}
      <Box><Typography variant="subtitle2" component="h3">What we sent</Typography><Box component="pre" tabIndex={0} sx={textBlock}>{prettyJson(d.payload)}</Box></Box>
      {d.responseStatus ? <Box><Typography variant="subtitle2" component="h3">Your server answered {d.responseStatus}</Typography>{d.responseBody ? <Box component="pre" tabIndex={0} sx={textBlock}>{d.responseBody}</Box> : <Typography variant="body2" color="textSecondary">With no text.</Typography>}</Box> : null}
    </Box>
  );
}
