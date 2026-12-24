'use client';

import { Alert, Box, Button, MenuItem, Paper, TextField, Typography } from '@mui/material';
import { useState } from 'react';
import type { ChangeEvent } from 'react';
import { usePermission } from '../../../core/auth';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { RowActions } from '../../../shared/components/RowActions/RowActions';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import { useSave } from '../../../shared/hooks/useSave';
import { downloadCsv, toCsv } from '../../../shared/utils/csv';
import { formatDateTime, formatNumber } from '../../../shared/utils/format';
import { BranchSelect } from '../../qr-codes/components/AssignmentFields';
import { useTemplates } from '../../templates/api';
import { bulkApi, useBulkJobs } from '../api';
import type { BulkResult } from '../api';

const downloadSample = () => downloadCsv('qr-codes-sample', toCsv(['name', 'url', 'mode', 'tags'], [['Table 1', 'https://example.com/table/1', 'static', 'tables|print'], ['Table 2', 'https://example.com/table/2', 'dynamic', 'tables']]));

export function BulkPage() {
  const [file, setFile] = useState<{ name: string; csv: string } | null>(null);
  const [jobName, setJobName] = useState('');
  const [branchId, setBranchId] = useState<number | null>(null);
  const [templateId, setTemplateId] = useState('');
  const [checked, setChecked] = useState<BulkResult | null>(null);
  const [readError, setReadError] = useState('');
  const { data: templates } = useTemplates(usePermission('template.view'));
  const jobs = useBulkJobs();
  const request = (csv: string, validateOnly: boolean) => bulkApi.run({ jobName: jobName || file?.name || 'Bulk job', csv, branchId, design: templates?.find((t) => String(t.id) === templateId)?.design, validateOnly });
  const check = useSave({ save: (csv: string) => request(csv, true), refresh: [], onDone: setChecked });
  const run = useSave({ save: () => request(file!.csv, false), refresh: ['bulk-jobs', 'qr-codes', 'dashboard', 'billing'], success: 'QR codes created. Download them below.', onDone: () => { setFile(null); setChecked(null); setJobName(''); } });

  const pick = async (event: ChangeEvent<HTMLInputElement>) => {
    const picked = event.target.files?.[0];
    event.target.value = '';
    if (!picked) return;
    setChecked(null);
    run.reset();
    if (picked.size > 1_000_000) { setReadError('The file is larger than 1 MB.'); return; }
    setReadError('');
    const csv = await picked.text();
    const name = picked.name.replace(/\.csv$/i, '');
    setFile({ name, csv });
    setJobName((current) => current || name);
    check.mutate(csv);
  };

  return (
    <>
      <PageHeader title="Bulk generation" description="Create up to 500 link codes from one CSV file." actions={<Button onClick={downloadSample}>Download sample CSV</Button>} />
      <Paper variant="outlined" sx={{ p: { xs: 2, md: 3 }, borderRadius: 2, mb: 3 }}>
        {readError ? <Alert severity="error" sx={{ mb: 2 }}>{readError}</Alert> : null}
        <ErrorNotice error={check.error ?? run.error} />
        <Box sx={{ display: 'flex', gap: 2, flexWrap: 'wrap', alignItems: 'center' }}>
          <Button component="label" variant={checked ? 'outlined' : 'contained'} disabled={check.isPending || run.isPending}>
            {check.isPending ? 'Checking…' : file ? 'Choose another file' : 'Choose CSV file'}
            <Box component="input" type="file" accept=".csv,text/csv" onChange={pick} sx={{ position: 'absolute', width: 1, height: 1, opacity: 0 }} />
          </Button>
          <Typography variant="body2" color="textSecondary">{file ? `${file.name}.csv` : 'Columns: name, url, and optionally mode and tags'}</Typography>
        </Box>
        {checked ? (
          <Box sx={{ mt: 3 }}>
            <Alert severity={checked.invalid ? 'warning' : 'success'} sx={{ mb: 2 }}>
              {checked.invalid ? `${formatNumber(checked.valid)} of ${formatNumber(checked.total)} rows can be created. Rows with a problem are skipped.` : `All ${formatNumber(checked.total)} rows are ready.`}
            </Alert>
            {checked.invalid ? (
              <Box sx={{ mb: 2 }}><DataTable rows={checked.rows.filter((r) => !r.valid)} getRowKey={(r) => r.row} exportFileName="rows-with-problems" columns={[
                { id: 'row', label: 'Row', exportValue: (r) => r.row, render: (r) => r.row }, { id: 'name', label: 'Name', exportValue: (r) => r.name, render: (r) => r.name ?? '—' },
                { id: 'url', label: 'Link', exportValue: (r) => r.url, render: (r) => <Box sx={{ overflowWrap: 'anywhere' }}>{r.url ?? '—'}</Box> }, { id: 'error', label: 'Problem', exportValue: (r) => r.error, render: (r) => r.error },
              ]} /></Box>
            ) : null}
            <Box sx={{ display: 'flex', gap: 2, flexWrap: 'wrap', alignItems: 'flex-start' }}>
              <TextField label="Job name" value={jobName} onChange={(e) => setJobName(e.target.value)} slotProps={{ htmlInput: { maxLength: 200 } }} />
              <BranchSelect value={branchId} onChange={setBranchId} />
              {templates?.length ? <TextField select label="Design" value={templateId} onChange={(e) => setTemplateId(e.target.value)} sx={{ minWidth: 180 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}><MenuItem value="">Black and white</MenuItem>{templates.map((t) => <MenuItem key={t.id} value={String(t.id)}>{t.name}</MenuItem>)}</TextField> : null}
              <Button variant="contained" disabled={!checked.valid || run.isPending} onClick={() => run.mutate()}>{run.isPending ? 'Creating…' : `Create ${formatNumber(checked.valid)} QR codes`}</Button>
            </Box>
          </Box>
        ) : null}
      </Paper>
      <Typography variant="h5" component="h2" sx={{ mb: 1.5 }}>Past jobs</Typography>
      <DataTable rows={jobs.data ?? []} loading={jobs.isLoading} error={jobs.error} onRetry={() => void jobs.refetch()} getRowKey={(j) => j.id} exportable={false} emptyTitle="No jobs yet" emptyDescription="Finished jobs appear here with their downloads." columns={[
        { id: 'name', label: 'Job', render: (j) => j.name }, { id: 'status', label: 'Status', render: (j) => <StatusChip status={j.status} /> },
        { id: 'created', label: 'Created', align: 'right', render: (j) => `${formatNumber(j.processed - j.failed)} of ${formatNumber(j.total)}` }, { id: 'time', label: 'Finished', render: (j) => formatDateTime(j.completedAt) },
        { id: 'actions', label: 'Download', align: 'right', render: (j) => <RowActions row={j} actions={[{ label: 'SVG', onClick: () => bulkApi.download(j.id, 'svg') }, { label: 'PNG', onClick: () => bulkApi.download(j.id, 'png') }]} /> },
      ]} />
    </>
  );
}
