'use client';

import { Box, MenuItem, TextField } from '@mui/material';
import { useState } from 'react';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { useListState } from '../../../shared/hooks/useListState';
import { formatDateTime, humanize } from '../../../shared/utils/format';
import { describeAction, useAuditLogs } from '../api';

const ENTITIES = [['qr_code', 'QR codes'], ['campaign', 'Campaigns'], ['branch', 'Branches'], ['user', 'Members'], ['role', 'Roles'], ['organization', 'Organization'], ['invoice', 'Invoices'], ['api_key', 'API keys'], ['bulk_job', 'Bulk jobs'], ['qr_template', 'Templates'], ['custom_domain', 'Domains'], ['branding', 'Branding']];

/** "url: https://a, reason: x" from the stored JSON. */
export function describeValues(json: string | null): string {
  if (!json) return '';
  try {
    const value = JSON.parse(json) as unknown;
    if (typeof value !== 'object' || value === null || Array.isArray(value)) return json;
    return Object.entries(value).filter(([, v]) => v !== null && v !== '').map(([k, v]) => `${humanize(k.replace(/^qrName$/, 'name').replace(/([A-Z])/g, ' $1').toLowerCase())}: ${typeof v === 'object' ? JSON.stringify(v) : String(v)}`).join(', ');
  } catch {
    return json;
  }
}

export function AuditLogPage() {
  const list = useListState();
  const [entityType, setEntityType] = useState('');
  const { data, isLoading, error, refetch } = useAuditLogs({ pageNumber: list.page + 1, pageSize: list.pageSize, entityType: entityType || undefined });
  return (
    <>
      <PageHeader title="Audit log" description="Who changed what in this organization. Entries can’t be edited or deleted." />
      <TextField select label="Show" value={entityType} onChange={(e) => { setEntityType(e.target.value); list.handlePageChange(0); }} sx={{ minWidth: 180, mb: 2 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
        <MenuItem value="">Everything</MenuItem>{ENTITIES.map(([value, label]) => <MenuItem key={value} value={value}>{label}</MenuItem>)}
      </TextField>
      <DataTable
        rows={data?.items ?? []} loading={isLoading} error={error} onRetry={() => void refetch()} getRowKey={(l) => l.id} exportFileName="audit-log" emptyTitle="No entries" emptyDescription="Changes appear here."
        totalCount={data?.totalCount} page={list.page} pageSize={list.pageSize} onPageChange={list.handlePageChange} onPageSizeChange={list.handlePageSizeChange}
        columns={[
          { id: 'time', label: 'Time', exportValue: (l) => l.occurredAt, render: (l) => <Box sx={{ whiteSpace: 'nowrap' }}>{formatDateTime(l.occurredAt)}</Box> },
          { id: 'action', label: 'Action', exportValue: (l) => l.action, render: (l) => describeAction(l.action) },
          { id: 'actor', label: 'By', exportValue: (l) => l.actorName, render: (l) => l.actorName ?? 'System or API key' },
          { id: 'before', label: 'Before', exportValue: (l) => l.oldValues, render: (l) => <Box sx={{ maxWidth: 280, overflowWrap: 'anywhere' }}>{describeValues(l.oldValues)}</Box> },
          { id: 'after', label: 'After', exportValue: (l) => l.newValues, render: (l) => <Box sx={{ maxWidth: 320, overflowWrap: 'anywhere' }}>{describeValues(l.newValues)}</Box> },
        ]}
      />
    </>
  );
}
