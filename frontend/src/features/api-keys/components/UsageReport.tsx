import { Box, Chip, MenuItem, Paper, Table, TableBody, TableCell, TableHead, TableRow, TextField, Typography } from '@mui/material';
import { useState } from 'react';
import type { ReactNode } from 'react';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { LoadingSpinner } from '../../../shared/components/LoadingSpinner/LoadingSpinner';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { KpiRow } from '../../../shared/components/StatCard/StatCard';
import { usePagination } from '../../../shared/hooks/usePagination';
import { formatDate, formatDateTime, formatNumber, toDateInput } from '../../../shared/utils/format';
import { ScanTrend } from '../../analytics/components/ScanTrend';
import { errorRate, statusLabel, useApiCalls, useApiKeys, useUsageSummary } from '../api';
import type { ApiCallResult } from '../api';

const code = { fontFamily: 'monospace', overflowWrap: 'anywhere' } as const;

function lastDays(days: number) {
  const from = new Date();
  from.setDate(from.getDate() - days + 1);
  return { from: toDateInput(from), to: toDateInput(new Date()) };
}

/** Requests made with the organization's API keys: totals, per day, per key, per endpoint, then each request. */
export function UsageReport() {
  const [period, setPeriod] = useState('7');
  const [range, setRange] = useState(() => lastDays(7));
  const [keyId, setKeyId] = useState('');
  const [result, setResult] = useState<ApiCallResult | ''>('');
  const paging = usePagination();
  const keys = useApiKeys();
  const query = { ...range, apiKeyId: keyId ? Number(keyId) : undefined };
  const { data, error, isLoading } = useUsageSummary(query);
  const calls = useApiCalls({ ...query, result: result || undefined, pageNumber: paging.page + 1, pageSize: paging.pageSize });
  const change = (apply: () => void) => { apply(); paging.reset(); };

  return (
    <>
      <Box sx={{ display: 'flex', gap: 1.5, flexWrap: 'wrap', mb: 2.5 }}>
        <TextField select label="Period" value={period} sx={{ minWidth: 160 }} onChange={(e) => change(() => { setPeriod(e.target.value); if (e.target.value !== 'custom') setRange(lastDays(Number(e.target.value))); })}>
          {[['1', 'Today'], ['7', 'Last 7 days'], ['30', 'Last 30 days'], ['90', 'Last 90 days'], ['custom', 'Custom dates']].map(([value, label]) => <MenuItem key={value} value={value}>{label}</MenuItem>)}
        </TextField>
        {period === 'custom' ? <>
          <TextField type="date" label="From" value={range.from} onChange={(e) => e.target.value && change(() => setRange({ ...range, from: e.target.value }))} slotProps={{ inputLabel: { shrink: true }, htmlInput: { max: range.to } }} />
          <TextField type="date" label="To" value={range.to} onChange={(e) => e.target.value && change(() => setRange({ ...range, to: e.target.value }))} slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: range.from } }} />
        </> : null}
        <TextField select label="API key" value={keyId} sx={{ minWidth: 160 }} onChange={(e) => change(() => setKeyId(e.target.value))} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
          <MenuItem value="">All keys</MenuItem>{keys.data?.map((k) => <MenuItem key={k.id} value={String(k.id)}>{k.name}</MenuItem>)}
        </TextField>
      </Box>
      <ErrorNotice error={error} />
      {isLoading ? <LoadingSpinner /> : null}
      {data && !error ? <>
        <KpiRow columns={3} items={[
          { title: 'Requests', value: formatNumber(data.requests) },
          { title: 'Errors', value: formatNumber(data.errors), caption: `${errorRate(data.errors, data.requests)} of requests` },
          { title: 'Average time', value: `${formatNumber(data.averageMs)} ms` },
        ]} />
        <Section title="Requests per day">
          <Box sx={{ px: 2.5, pb: 2.5 }}>
            <ScanTrend data={data.daily.map((d) => ({ date: d.date, scans: d.requests }))} unit={['request', 'requests']} />
            <Box component="details" sx={{ mt: 1.5 }}>
              <Typography component="summary" variant="body2" sx={{ cursor: 'pointer', color: 'text.secondary' }}>Show as a table</Typography>
              <Box sx={{ maxHeight: 280, overflowY: 'auto', mt: 1 }}><Counts head={['Day', 'Requests', 'Errors']} rows={data.daily.map((d) => [d.date, formatDate(d.date), d.requests, d.errors])} /></Box>
            </Box>
          </Box>
        </Section>
        {data.requests > 0 ? <>
          {keyId ? null : <Section title="By key"><Counts head={['Key', 'Requests', 'Errors']} rows={data.keys.map((k) => [k.apiKeyId, k.keyName, k.requests, k.errors])} /></Section>}
          <Section title="By endpoint"><Counts head={['Endpoint', 'Requests', 'Rejected', 'Failed', 'Average ms']} rows={data.endpoints.map((e) => [`${e.method} ${e.endpoint}`, <Box key="e" component="span" sx={code}>{e.method} {e.endpoint}</Box>, e.requests, e.rejected, e.failed, e.averageMs])} /></Section>
        </> : null}
      </> : null}

      <Box sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 2, flexWrap: 'wrap', mt: 3, mb: 1.5 }}>
        <Typography variant="h6" component="h2">Requests</Typography>
        <TextField select label="Result" value={result} sx={{ minWidth: 180 }} onChange={(e) => change(() => setResult(e.target.value as ApiCallResult | ''))} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
          <MenuItem value="">All results</MenuItem><MenuItem value="success">Success</MenuItem><MenuItem value="rejected">Rejected (4xx)</MenuItem><MenuItem value="failed">Failed (5xx)</MenuItem>
        </TextField>
      </Box>
      <DataTable
        rows={calls.data?.items ?? []} loading={calls.isLoading} error={calls.error} onRetry={() => void calls.refetch()} getRowKey={(c) => c.id} exportFileName="api-requests" emptyTitle="No requests" emptyDescription="Requests made with your API keys appear here a few seconds later."
        totalCount={calls.data?.totalCount} page={paging.page} pageSize={paging.pageSize} onPageChange={paging.handlePageChange} onPageSizeChange={paging.handlePageSizeChange}
        columns={[
          { id: 'time', label: 'Time', exportValue: (c) => c.occurredAt, render: (c) => <Box sx={{ whiteSpace: 'nowrap' }}>{formatDateTime(c.occurredAt)}</Box> },
          { id: 'key', label: 'Key', exportValue: (c) => c.keyName, render: (c) => c.keyName },
          { id: 'endpoint', label: 'Endpoint', exportValue: (c) => `${c.method} ${c.endpoint}`, render: (c) => <Box component="span" sx={code}>{c.method} {c.endpoint}</Box> },
          { id: 'status', label: 'Result', exportValue: (c) => c.status, render: (c) => <Chip size="small" variant="outlined" color={c.status < 400 ? 'success' : c.status < 500 ? 'warning' : 'error'} label={statusLabel(c.status)} /> },
          { id: 'duration', label: 'Time taken', align: 'right', exportValue: (c) => c.durationMs, render: (c) => `${formatNumber(c.durationMs)} ms` },
          { id: 'request', label: 'Request ID', exportValue: (c) => c.requestId, render: (c) => <Box component="span" sx={code}>{c.requestId}</Box> },
        ]}
      />
      <Typography variant="body2" color="textSecondary" sx={{ mt: 2 }}>Individual requests are deleted after some time, usually 90 days. Addresses are shown without their values. Days follow your organization’s time zone.</Typography>
    </>
  );
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return <Paper variant="outlined" component="section" sx={{ borderRadius: 2, mb: 2, overflowX: 'auto' }}><Typography variant="h6" component="h2" sx={{ p: 2.5, pb: 1.5 }}>{title}</Typography>{children}</Paper>;
}

/** Each row: its key, its name, then numbers. */
function Counts({ head, rows }: { head: string[]; rows: [key: string | number, name: ReactNode, ...counts: number[]][] }) {
  return (
    <Table size="small">
      <TableHead><TableRow>{head.map((h, i) => <TableCell key={h} align={i ? 'right' : 'left'}>{h}</TableCell>)}</TableRow></TableHead>
      <TableBody>{rows.map(([key, name, ...counts]) => <TableRow key={key}><TableCell>{name}</TableCell>{counts.map((n, i) => <TableCell key={head[i + 1]} align="right">{formatNumber(n)}</TableCell>)}</TableRow>)}</TableBody>
    </Table>
  );
}
