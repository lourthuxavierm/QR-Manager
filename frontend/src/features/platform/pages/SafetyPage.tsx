'use client';

import { Box, Button, FormControlLabel, Switch, TextField, Typography } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { api } from '../../../core/api';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { RowActions } from '../../../shared/components/RowActions/RowActions';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import { useSave } from '../../../shared/hooks/useSave';
import { formatDate, formatDateTime } from '../../../shared/utils/format';

interface Report { id: number; qrCodeId: number | null; qrName: string | null; organizationName: string | null; url: string | null; reason: string; details: string | null; reporterEmail: string | null; status: string; createdAt: string; hasPassword: boolean; otherUrls: string[] }
interface BlockedDomain { id: number; domain: string; reason: string | null; isActive: boolean; createdAt: string }

export function SafetyPage() {
  const [openOnly, setOpenOnly] = useState(true);
  const [adding, setAdding] = useState(false);
  const reports = useQuery({ queryKey: ['platform', 'reports', openOnly], queryFn: () => api.get<Report[]>('/platform/abuse-reports', { openOnly }) });
  const domains = useQuery({ queryKey: ['platform', 'domains'], queryFn: () => api.get<BlockedDomain[]>('/platform/blocked-domains') });
  const review = useSave({ save: ({ id, block }: { id: number; block: boolean }) => api.post(`/platform/abuse-reports/${id}/review`, { block }), refresh: ['platform'] });
  const toggle = useSave({ save: ({ id, isActive }: { id: number; isActive: boolean }) => api.put(`/platform/blocked-domains/${id}`, { isActive }), refresh: ['platform'] });
  const pending = (r: Report) => r.status === 'open' || r.status === 'under_review';
  return (
    <>
      <PageHeader title="Safety" description="Reported links and blocked websites, across all organizations." />
      <FormControlLabel sx={{ mb: 1 }} control={<Switch checked={openOnly} onChange={(e) => setOpenOnly(e.target.checked)} />} label="Open reports only" />
      <DataTable rows={reports.data ?? []} loading={reports.isLoading} error={reports.error} onRetry={() => void reports.refetch()} getRowKey={(r) => r.id} exportFileName="abuse-reports" emptyTitle="No reports" emptyDescription="Reports from the public form appear here." columns={[
        { id: 'time', label: 'Reported', exportValue: (r) => r.createdAt, render: (r) => formatDateTime(r.createdAt) },
        { id: 'url', label: 'Link', exportValue: (r) => [r.url, ...r.otherUrls].join(' '), render: (r) => <Box sx={{ maxWidth: 300, overflowWrap: 'anywhere' }}>{r.url ?? '—'}{r.otherUrls.map((url) => <Typography key={url} variant="body2" color="textSecondary">Also opens {url}</Typography>)}{r.hasPassword ? <Typography variant="body2" color="textSecondary">Asks visitors for a password</Typography> : null}</Box> },
        { id: 'owner', label: 'QR code', exportValue: (r) => `${r.qrName} / ${r.organizationName}`, render: (r) => <><Typography variant="body2">{r.qrName ?? '—'}</Typography><Typography variant="body2" color="textSecondary">{r.organizationName}</Typography></> },
        { id: 'reason', label: 'Reason', exportValue: (r) => r.reason, render: (r) => <Box sx={{ maxWidth: 260, overflowWrap: 'anywhere' }}>{r.reason}{r.details ? `: ${r.details}` : ''}</Box> },
        { id: 'status', label: 'Status', exportValue: (r) => r.status, render: (r) => <StatusChip status={r.status} label={r.status === 'actioned' ? 'Blocked' : r.status === 'rejected' ? 'Dismissed' : undefined} /> },
        { id: 'actions', label: 'Actions', align: 'right', render: (r) => <RowActions row={r} actions={[
          { label: 'Dismiss', hidden: (x) => !pending(x), onClick: (x) => review.mutateAsync({ id: x.id, block: false }), successMessage: 'Report dismissed.' },
          { label: 'Block code', color: 'error', hidden: (x) => !pending(x), onClick: (x) => review.mutateAsync({ id: x.id, block: true }), successMessage: 'The QR code is blocked.', confirm: { title: 'Block this QR code?', message: 'It stops opening its link at once, and the owner can’t undo it.' } },
        ]} /> },
      ]} />
      <Box sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', mt: 4, mb: 1.5 }}><Typography variant="h5" component="h2">Blocked websites</Typography><Button variant="contained" onClick={() => setAdding(true)}>Block a website</Button></Box>
      <DataTable rows={domains.data ?? []} loading={domains.isLoading} error={domains.error} onRetry={() => void domains.refetch()} getRowKey={(d) => d.id} exportFileName="blocked-websites" emptyTitle="No blocked websites" emptyDescription="Codes that point to a blocked website stop redirecting." columns={[
        { id: 'domain', label: 'Website', exportValue: (d) => d.domain, render: (d) => d.domain }, { id: 'reason', label: 'Reason', exportValue: (d) => d.reason, render: (d) => d.reason ?? '—' },
        { id: 'added', label: 'Added', exportValue: (d) => d.createdAt, render: (d) => formatDate(d.createdAt) }, { id: 'state', label: 'Status', exportValue: (d) => (d.isActive ? 'blocked' : 'allowed'), render: (d) => <StatusChip status={d.isActive ? 'blocked' : 'allowed'} /> },
        { id: 'actions', label: 'Actions', align: 'right', render: (d) => <RowActions row={d} actions={[{ label: d.isActive ? 'Allow again' : 'Block', onClick: (x) => toggle.mutateAsync({ id: x.id, isActive: !x.isActive }), successMessage: 'Website updated.' }]} /> },
      ]} />
      {adding ? <BlockForm onClose={() => setAdding(false)} /> : null}
    </>
  );
}

function BlockForm({ onClose }: { onClose: () => void }) {
  const [domain, setDomain] = useState('');
  const [reason, setReason] = useState('');
  const save = useSave({ save: () => api.post('/platform/blocked-domains', { domain, reason: reason || null }), refresh: ['platform'], success: 'Website blocked.', onDone: onClose });
  return (
    <FormDrawer open title="Block a website" submitLabel="Block" onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending}>
      <ErrorNotice error={save.error} />
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}><TextField label="Domain" required placeholder="example.com" helperText="Subdomains are blocked too" value={domain} onChange={(e) => setDomain(e.target.value)} /><TextField label="Reason" value={reason} onChange={(e) => setReason(e.target.value)} slotProps={{ htmlInput: { maxLength: 500 } }} /></Box>
    </FormDrawer>
  );
}
