'use client';

import DownloadIcon from '@mui/icons-material/DownloadOutlined';
import { Alert, Box, Button, Link, MenuItem, Paper, Table, TableBody, TableCell, TableHead, TableRow, TextField, Typography } from '@mui/material';
import NextLink from 'next/link';
import { useState } from 'react';
import { getErrorMessage } from '../../../core/api';
import { LoadingSpinner } from '../../../shared/components/LoadingSpinner/LoadingSpinner';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { KpiRow } from '../../../shared/components/StatCard/StatCard';
import { useNotify } from '../../../shared/hooks/useNotify';
import { formatDate, formatNumber, toDateInput } from '../../../shared/utils/format';
import { BranchSelect } from '../../qr-codes/components/AssignmentFields';
import { exportAnalytics, useAnalytics } from '../api';
import type { AnalyticsQuery } from '../api';
import { CategoryBars } from './CategoryBars';
import { ScanTrend } from './ScanTrend';

const PRESETS = [{ value: '7', label: 'Last 7 days' }, { value: '30', label: 'Last 30 days' }, { value: '90', label: 'Last 90 days' }, { value: 'custom', label: 'Custom dates' }];

function lastDays(days: number) {
  const from = new Date();
  from.setDate(from.getDate() - days + 1);
  return { from: toDateInput(from), to: toDateInput(new Date()) };
}

/** Scan report for the organization, one campaign or one code. */
export function AnalyticsReport({ qrCodeId, campaignId }: { qrCodeId?: number; campaignId?: number }) {
  const notify = useNotify();
  const [preset, setPreset] = useState('30');
  const [range, setRange] = useState(() => lastDays(30));
  const [branchId, setBranchId] = useState<number | null>(null);
  const [exporting, setExporting] = useState(false);
  const query: AnalyticsQuery = { ...range, qrCodeId, campaignId, branchId: branchId ?? undefined };
  const { data, error, isLoading } = useAnalytics(query);
  const single = qrCodeId !== undefined;
  const change = data && data.previousScans > 0 ? Math.round(((data.scans - data.previousScans) / data.previousScans) * 100) : null;

  const download = async () => {
    setExporting(true);
    try {
      await exportAnalytics(query);
    } catch (e) {
      notify.error(getErrorMessage(e));
    } finally {
      setExporting(false);
    }
  };

  return (
    <>
      <Box sx={{ display: 'flex', gap: 1.5, flexWrap: 'wrap', mb: 2.5, alignItems: 'center' }}>
        <TextField select label="Period" value={preset} sx={{ minWidth: 160 }} onChange={(e) => { setPreset(e.target.value); if (e.target.value !== 'custom') setRange(lastDays(Number(e.target.value))); }}>
          {PRESETS.map((p) => <MenuItem key={p.value} value={p.value}>{p.label}</MenuItem>)}
        </TextField>
        {preset === 'custom' ? <>
          <TextField type="date" label="From" value={range.from} onChange={(e) => e.target.value && setRange({ ...range, from: e.target.value })} slotProps={{ inputLabel: { shrink: true }, htmlInput: { max: range.to } }} />
          <TextField type="date" label="To" value={range.to} onChange={(e) => e.target.value && setRange({ ...range, to: e.target.value })} slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: range.from } }} />
        </> : null}
        {single || campaignId ? null : <BranchSelect value={branchId} onChange={setBranchId} emptyLabel="All branches" />}
        <Box sx={{ flexGrow: 1 }} />
        <Button startIcon={<DownloadIcon />} disabled={!data || exporting} onClick={() => void download()}>Export CSV</Button>
      </Box>
      <ErrorNotice error={error} />
      {isLoading ? <LoadingSpinner /> : null}
      {data && !error ? <>
        <KpiRow columns={3} items={[
          { title: 'Scans', value: formatNumber(data.scans), trend: change === null ? undefined : `${Math.abs(change)}%`, trendDown: (change ?? 0) < 0, caption: 'No scans in the period before' },
          { title: 'Average per day', value: formatNumber(Math.round((data.scans / data.daily.length) * 10) / 10) },
          { title: 'Filtered requests', value: formatNumber(data.filteredBots), caption: 'Bots and link previews, not counted' },
        ]} />
        <Paper variant="outlined" component="section" sx={{ p: 2.5, borderRadius: 2, mb: 2 }}>
          <Typography variant="h6" component="h3" sx={{ mb: 1.5 }}>Scans per day</Typography>
          <ScanTrend data={data.daily} />
          <Box component="details" sx={{ mt: 1.5 }}>
            <Typography component="summary" variant="body2" sx={{ cursor: 'pointer', color: 'text.secondary' }}>Show as a table</Typography>
            <Box sx={{ maxHeight: 280, overflowY: 'auto', mt: 1 }}>
              <Table size="small"><TableHead><TableRow><TableCell>Day</TableCell><TableCell align="right">Scans</TableCell></TableRow></TableHead>
                <TableBody>{data.daily.map((d) => <TableRow key={d.date}><TableCell>{formatDate(d.date)}</TableCell><TableCell align="right">{formatNumber(d.scans)}</TableCell></TableRow>)}</TableBody></Table>
            </Box>
          </Box>
        </Paper>
        {data.detailsFrom ? <Alert severity="info" sx={{ mb: 2 }}>Device, system, browser and country details are available from {formatDate(data.detailsFrom)}. Scan totals cover the whole period.</Alert> : null}
        <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: 'repeat(2, minmax(0, 1fr))' } }}>
          <CategoryBars title="Devices" data={data.devices} />
          <CategoryBars title="Operating systems" data={data.operatingSystems} />
          <CategoryBars title="Browsers" data={data.browsers} />
          <CategoryBars title="Countries" data={data.countries} />
        </Box>
        {single ? null : (
          <Paper variant="outlined" component="section" sx={{ borderRadius: 2, mt: 2, overflowX: 'auto' }}>
            <Typography variant="h6" component="h3" sx={{ p: 2.5, pb: 1.5 }}>Top QR codes</Typography>
            {data.topCodes.length === 0 ? <Typography variant="body2" color="textSecondary" sx={{ px: 2.5, pb: 2.5 }}>No scans in this period.</Typography> : (
              <Table size="small"><TableHead><TableRow><TableCell>QR code</TableCell><TableCell align="right">Scans</TableCell></TableRow></TableHead>
                <TableBody>{data.topCodes.map((c) => <TableRow key={c.id}><TableCell><Link component={NextLink} href={`/qr-codes/${c.id}`} underline="hover">{c.name}</Link></TableCell><TableCell align="right">{formatNumber(c.scans)}</TableCell></TableRow>)}</TableBody></Table>
            )}
          </Paper>
        )}
        <Typography variant="body2" color="textSecondary" sx={{ mt: 2 }}>A scan is one opening of the short link. It is not a count of people, and country is approximate. Days follow your organization’s time zone.</Typography>
      </> : null}
    </>
  );
}
