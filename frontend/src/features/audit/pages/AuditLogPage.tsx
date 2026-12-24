'use client';

import { Alert, Box, Button, Chip, MenuItem, Tab, Tabs, TextField } from '@mui/material';
import { useState } from 'react';
import { getErrorMessage } from '../../../core/api/errors';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { useNotify } from '../../../shared/hooks/useNotify';
import { usePagination } from '../../../shared/hooks/usePagination';
import { formatDateTime, formatNumber, humanize } from '../../../shared/utils/format';
import { describeAction, describeActor, exportAuditLogs, useAuditLogs, useAuditOptions } from '../api';
import type { AuditFilter, AuditLogEntry } from '../api';
import { AuditDetail } from '../components/AuditDetail';
import { SecurityEvents } from '../components/SecurityEvents';
import { dayStart, describeValues } from '../values';

/** The first part of an action code. */
const GROUPS = [['qr', 'QR codes'], ['campaign', 'Campaigns'], ['bulk', 'Bulk generation'], ['template', 'Templates'], ['branch', 'Branches'], ['member', 'Members'], ['account', 'Sign-in security'], ['role', 'Roles'], ['organization', 'Organization'], ['domain', 'Domains'], ['branding', 'Branding'], ['billing', 'Billing'], ['api_key', 'API keys'], ['webhook', 'Webhooks'], ['audit', 'Audit log']];

export function AuditLogPage() {
  const [tab, setTab] = useState('changes');
  const options = useAuditOptions();
  return (
    <>
      <PageHeader title="Audit log" description="Who changed what in this organization. Entries can’t be edited or deleted." />
      {options.data?.security ? (
        <Tabs value={tab} onChange={(_, value: string) => setTab(value)} sx={{ mb: 2 }} aria-label="Audit log">
          <Tab value="changes" label="Changes" id="audit-tab-changes" aria-controls="audit-panel" />
          <Tab value="security" label="Security" id="audit-tab-security" aria-controls="audit-panel" />
        </Tabs>
      ) : null}
      <Box id="audit-panel" {...(options.data?.security ? { role: 'tabpanel', 'aria-labelledby': `audit-tab-${tab}` } : {})}>
        {tab === 'security' ? <SecurityEvents /> : <Changes advanced={options.data?.advanced ?? false} people={options.data?.people ?? []} exportLimit={options.data?.exportLimit ?? 0} />}
      </Box>
    </>
  );
}

function Changes({ advanced, people, exportLimit }: { advanced: boolean; people: { id: number; name: string }[]; exportLimit: number }) {
  const paging = usePagination();
  const notify = useNotify();
  const [group, setGroup] = useState('');
  const [person, setPerson] = useState('');
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [record, setRecord] = useState<{ type: string; id: number } | null>(null);
  const [open, setOpen] = useState<AuditLogEntry | null>(null);
  const [exporting, setExporting] = useState(false);
  const filter: AuditFilter = { group: group || undefined, entityType: record?.type, entityId: record?.id, from: dayStart(from), to: dayStart(to, 1), personId: person ? Number(person) : undefined };
  const { data, isLoading, error, refetch } = useAuditLogs({ ...filter, pageNumber: paging.page + 1, pageSize: paging.pageSize });
  const filtered = Boolean(group || person || from || to || record);
  const change = (set: (value: string) => void) => (e: { target: { value: string } }) => { set(e.target.value); paging.reset(); };
  const clear = () => { setGroup(''); setPerson(''); setFrom(''); setTo(''); setRecord(null); paging.reset(); };
  const exportAll = async () => {
    setExporting(true);
    try {
      await exportAuditLogs(filter);
    } catch (e) {
      notify.error(getErrorMessage(e));
    } finally {
      setExporting(false);
    }
  };
  const total = data?.totalCount ?? 0;
  return (
    <>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 1.5, mb: 2, '& > .MuiTextField-root': { width: { xs: '100%', sm: 180 } } }}>
        <TextField select size="small" label="Show" value={group} onChange={change(setGroup)} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
          <MenuItem value="">Everything</MenuItem>{GROUPS.map(([value, label]) => <MenuItem key={value} value={value}>{label}</MenuItem>)}
        </TextField>
        {advanced ? (
          <>
            <TextField select size="small" label="Person" value={person} onChange={change(setPerson)} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
              <MenuItem value="">Anyone</MenuItem>{people.map((p) => <MenuItem key={p.id} value={String(p.id)}>{p.name}</MenuItem>)}
            </TextField>
            <TextField size="small" type="date" label="From" value={from} onChange={change(setFrom)} slotProps={{ inputLabel: { shrink: true }, htmlInput: { max: to || undefined } }} />
            <TextField size="small" type="date" label="To" value={to} onChange={change(setTo)} slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: from || undefined } }} />
          </>
        ) : null}
        {record ? <Chip label={`${humanize(record.type)} ${record.id}`} onDelete={() => { setRecord(null); paging.reset(); }} /> : null}
        {filtered ? <Button size="small" onClick={clear}>Clear filters</Button> : null}
      </Box>
      {advanced && total > exportLimit ? <Alert severity="info" sx={{ mb: 2 }}>An export holds the newest {formatNumber(exportLimit)} entries. Choose dates to export older ones.</Alert> : null}
      <DataTable
        rows={data?.items ?? []} loading={isLoading || exporting} error={error} onRetry={() => void refetch()} getRowKey={(l) => l.id} exportFileName="audit-log" onExport={advanced ? () => void exportAll() : undefined}
        emptyTitle={filtered ? 'No matching entries' : 'No entries'} emptyDescription={filtered ? 'Change or clear the filters.' : 'Changes appear here.'}
        totalCount={total} page={paging.page} pageSize={paging.pageSize} onPageChange={paging.handlePageChange} onPageSizeChange={paging.handlePageSizeChange}
        columns={[
          { id: 'time', label: 'Time', exportValue: (l) => l.occurredAt, render: (l) => <Box sx={{ whiteSpace: 'nowrap' }}>{formatDateTime(l.occurredAt)}</Box> },
          { id: 'action', label: 'Action', exportValue: (l) => l.action, render: (l) => describeAction(l.action) },
          { id: 'actor', label: 'By', exportValue: describeActor, render: describeActor },
          ...(advanced ? [{ id: 'ip', label: 'IP address', exportValue: (l: AuditLogEntry) => l.ipAddress, render: (l: AuditLogEntry) => l.ipAddress ?? '—' }] : []),
          { id: 'before', label: 'Before', exportValue: (l) => l.oldValues, render: (l) => <Box sx={{ minWidth: l.oldValues ? 160 : undefined, maxWidth: 280, overflowWrap: 'anywhere' }}>{describeValues(l.oldValues)}</Box> },
          { id: 'after', label: 'After', exportValue: (l) => l.newValues, render: (l) => <Box sx={{ minWidth: l.newValues ? 200 : undefined, maxWidth: 320, overflowWrap: 'anywhere' }}>{describeValues(l.newValues)}</Box> },
          { id: 'actions', label: 'Details', align: 'right', render: (l) => <Button size="small" aria-label={`Details of ${describeAction(l.action)}, ${formatDateTime(l.occurredAt)}`} onClick={() => setOpen(l)}>View</Button> },
        ]}
      />
      {open ? <AuditDetail entry={open} advanced={advanced} onClose={() => setOpen(null)} onRecord={(l) => { clear(); setRecord({ type: l.entityType, id: l.entityId! }); setOpen(null); }} /> : null}
    </>
  );
}
