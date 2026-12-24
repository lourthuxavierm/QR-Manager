'use client';

import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import { Alert, Box, Button, Chip, IconButton, Link, Paper, Tab, Table, TableBody, TableCell, TableHead, TableRow, Tabs, TextField, Tooltip, Typography } from '@mui/material';
import NextLink from 'next/link';
import { useState } from 'react';
import type { ReactNode } from 'react';
import { getErrorMessage, saveBlob } from '../../../core/api';
import { usePermission } from '../../../core/auth';
import { ConfirmDialog } from '../../../shared/components/ConfirmDialog/ConfirmDialog';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { QueryBoundary } from '../../../shared/components/QueryBoundary/QueryBoundary';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import { useNotify } from '../../../shared/hooks/useNotify';
import { useSave } from '../../../shared/hooks/useSave';
import { formatDateTime } from '../../../shared/utils/format';
import { AnalyticsReport } from '../../analytics/components/AnalyticsReport';
import { qrCodesApi, useDestinations, useQrCode } from '../api';
import { BranchSelect, TagInput } from '../components/AssignmentFields';
import { DesignEditor } from '../components/DesignEditor';
import { QrImage, useQrSvg } from '../components/QrPreview';
import { CONTENT_TYPES } from '../contentFields';
import { designProblem, svgToPng } from '../qrRenderer';
import { RulesTab } from '../rules/RulesTab';
import type { QrCodeDetail, QrStatus } from '../types';

const REFRESH = ['qr-codes', 'dashboard', 'billing'];
const fileName = (name: string) => name.replace(/[^\p{L}\p{N} _-]+/gu, '-').trim().slice(0, 80) || 'qr-code';

export function QrCodeDetailPage({ id }: { id: number }) {
  return <QueryBoundary query={useQrCode(id)}>{(code) => <Detail key={code.id} code={code} />}</QueryBoundary>;
}

function Detail({ code }: { code: QrCodeDetail }) {
  const canUpdate = usePermission('qr.update');
  const canArchive = usePermission('qr.archive');
  const canAnalyse = usePermission('analytics.view') && code.mode === 'dynamic';
  const [tab, setTab] = useState('overview');
  const [editing, setEditing] = useState(false);
  const [confirm, setConfirm] = useState<QrStatus | null>(null);
  const status = useSave({ save: (next: QrStatus) => qrCodesApi.changeStatus(code.id, next), refresh: REFRESH, success: 'Status updated.', onDone: () => setConfirm(null) });
  const locked = code.status === 'archived' || code.status === 'blocked';

  return (
    <>
      <PageHeader
        title={code.name}
        parents={[{ label: 'My QR codes', href: '/qr-codes' }]}
        description={<Box sx={{ display: 'flex', gap: 1, alignItems: 'center' }}><StatusChip status={code.status} />{CONTENT_TYPES[code.type].label}, {code.mode}</Box>}
        actions={<>
          {canUpdate ? <Button onClick={() => setEditing(true)}>Edit details</Button> : null}
          {canUpdate && code.mode === 'dynamic' && code.status === 'active' ? <Button onClick={() => setConfirm('paused')}>Pause</Button> : null}
          {canArchive && !locked ? <Button color="error" onClick={() => setConfirm('archived')}>Archive</Button> : null}
          {canUpdate && (code.status === 'paused' || code.status === 'archived') ? <Button variant="contained" disabled={status.isPending} onClick={() => status.mutate('active')}>Activate</Button> : null}
        </>}
      />
      {code.status === 'blocked' ? <Alert severity="error" sx={{ mb: 2 }}>This code was blocked after a safety review and no longer opens its link. Contact support if you think this is a mistake.</Alert> : null}
      {confirm ? null : <ErrorNotice error={status.error} />}

      <Tabs value={tab} onChange={(_, v: string) => setTab(v)} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 3, borderBottom: 1, borderColor: 'divider' }}>
        <Tab value="overview" label="Overview" />
        {canUpdate ? <Tab value="design" label="Design" /> : null}
        {code.mode === 'dynamic' ? <Tab value="rules" label="Rules" /> : null}
        {code.mode === 'dynamic' ? <Tab value="history" label="Destination history" /> : null}
        {canAnalyse ? <Tab value="analytics" label="Analytics" /> : null}
      </Tabs>

      {tab === 'overview' ? <Overview code={code} canChange={canUpdate && !locked} /> : null}
      {tab === 'design' ? <DesignTab code={code} /> : null}
      {tab === 'rules' ? <RulesTab code={code} canChange={canUpdate && !locked} /> : null}
      {tab === 'history' ? <HistoryTab id={code.id} /> : null}
      {tab === 'analytics' ? <AnalyticsReport qrCodeId={code.id} /> : null}

      {editing ? <EditDrawer code={code} onClose={() => setEditing(false)} /> : null}
      {confirm ? <ConfirmDialog
        open loading={status.isPending} danger={confirm === 'archived'}
        title={confirm === 'paused' ? 'Pause this code?' : 'Archive this code?'}
        message={<><ErrorNotice error={status.error} />{confirm === 'paused' ? 'People who scan it will see a “paused” page until you activate it again.'
          : code.mode === 'dynamic' ? 'People who scan it will see a “no longer used” page. You can activate it again later.' : 'It leaves your library. Printed copies keep working, because a static code holds its own content.'}</>}
        confirmLabel={confirm === 'paused' ? 'Pause' : 'Archive'}
        onConfirm={() => status.mutate(confirm)} onCancel={() => { setConfirm(null); status.reset(); }}
      /> : null}
    </>
  );
}

function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <Box sx={{ display: 'grid', gridTemplateColumns: { sm: '160px minmax(0, 1fr)' }, gap: { xs: 0.25, sm: 2 }, py: 1.25, borderBottom: '1px solid', borderColor: 'divider' }}>
      <Typography component="dt" variant="body2" color="textSecondary">{label}</Typography>
      <Typography component="dd" variant="body2" sx={{ m: 0, overflowWrap: 'anywhere' }}>{children}</Typography>
    </Box>
  );
}

function Overview({ code, canChange }: { code: QrCodeDetail; canChange: boolean }) {
  const notify = useNotify();
  const svg = useQrSvg(code.content, code.design);
  const copy = async (text: string) => {
    try {
      await navigator.clipboard.writeText(text);
      notify.success('Copied.');
    } catch {
      notify.error('Your browser blocked copying. Select the text and copy it.');
    }
  };
  const png = async () => {
    try {
      saveBlob(await svgToPng(svg, 1200), `${fileName(code.name)}.png`);
    } catch (error) {
      notify.error(getErrorMessage(error));
    }
  };

  return (
    <Box sx={{ display: 'grid', gap: 3, gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: '300px minmax(0, 1fr)' }, alignItems: 'start' }}>
      <Paper variant="outlined" sx={{ p: 2.5, borderRadius: 2 }}>
        <QrImage svg={svg} alt={`QR code for ${code.name}`} />
        <Box sx={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 1, mt: 2 }}>
          <Button variant="contained" onClick={() => void png()}>PNG</Button>
          <Button variant="outlined" onClick={() => saveBlob(new Blob([svg], { type: 'image/svg+xml' }), `${fileName(code.name)}.svg`)}>SVG</Button>
        </Box>
        <Typography variant="body2" color="textSecondary" sx={{ mt: 1.5 }}>Use SVG for print. Print at least 2 cm wide and scan a sample before a large run.</Typography>
      </Paper>
      <Box sx={{ minWidth: 0 }}>
        {code.mode === 'dynamic' && canChange ? <DestinationForm code={code} /> : null}
        <Box component="dl" sx={{ m: 0 }}>
          {code.shortUrl ? <Row label="Short link">{code.shortUrl}<Tooltip title="Copy"><IconButton size="small" aria-label="Copy short link" onClick={() => void copy(code.shortUrl!)}><ContentCopyIcon sx={{ fontSize: 16 }} /></IconButton></Tooltip></Row> : null}
          {code.standardUrl ? <Row label="Also works at">{code.standardUrl}</Row> : null}
          {code.destinationUrl
            ? <Row label="Opens"><Link href={code.destinationUrl} target="_blank" rel="noopener noreferrer">{code.destinationUrl}</Link></Row>
            : <Row label="Content"><Box component="span" sx={{ whiteSpace: 'pre-wrap' }}>{code.content}</Box></Row>}
          <Row label="Branch">{code.branchName ?? 'Whole organization'}</Row>
          <Row label="Campaigns">{code.campaigns.length ? code.campaigns.map((c, i) => <span key={c.id}>{i ? ', ' : ''}<Link component={NextLink} href={`/campaigns/${c.id}`}>{c.name}</Link></span>) : '—'}</Row>
          <Row label="Tags">{code.tags.length ? <Box component="span" sx={{ display: 'flex', gap: 0.5, flexWrap: 'wrap' }}>{code.tags.map((t) => <Chip key={t} label={t} size="small" component="span" />)}</Box> : '—'}</Row>
          <Row label="Created">{formatDateTime(code.createdAt)}{code.createdByName ? ` by ${code.createdByName}` : ''}</Row>
          <Row label="Last changed">{formatDateTime(code.updatedAt)}</Row>
        </Box>
      </Box>
    </Box>
  );
}

function DestinationForm({ code }: { code: QrCodeDetail }) {
  const [url, setUrl] = useState(code.destinationUrl ?? '');
  const [reason, setReason] = useState('');
  const save = useSave({
    save: () => qrCodesApi.changeDestination(code.id, { url, reason: reason || undefined }),
    refresh: REFRESH, success: 'Destination changed. New scans go there now.', onDone: (next) => { setUrl(next.destinationUrl ?? ''); setReason(''); },
  });
  const changed = url.trim() !== code.destinationUrl;
  return (
    <Paper variant="outlined" component="form" onSubmit={(e) => { e.preventDefault(); save.mutate(); }} sx={{ p: 2.5, borderRadius: 2, mb: 2 }}>
      <Typography variant="h5" component="h2" sx={{ mb: 2 }}>Destination</Typography>
      <ErrorNotice error={save.error} />
      <Box sx={{ display: 'grid', gap: 2 }}>
        <TextField label="Link" required value={url} onChange={(e) => setUrl(e.target.value)} />
        {changed ? <TextField label="Reason (optional)" value={reason} onChange={(e) => setReason(e.target.value)} slotProps={{ htmlInput: { maxLength: 500 } }} /> : null}
        <Button type="submit" variant="contained" disabled={!changed || save.isPending} sx={{ justifySelf: 'start' }}>Change destination</Button>
      </Box>
    </Paper>
  );
}

function DesignTab({ code }: { code: QrCodeDetail }) {
  const [design, setDesign] = useState(code.design);
  const svg = useQrSvg(code.content, design);
  const save = useSave({ save: () => qrCodesApi.updateDesign(code.id, design), refresh: ['qr-codes'], success: 'Design saved.' });
  return (
    <Box sx={{ display: 'grid', gap: 3, gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: 'minmax(0, 1fr) 300px' }, alignItems: 'start' }}>
      <Paper variant="outlined" sx={{ p: { xs: 2, md: 3 }, borderRadius: 2 }}><DesignEditor design={design} onChange={setDesign} /></Paper>
      <Paper variant="outlined" sx={{ p: 2.5, borderRadius: 2 }}>
        <QrImage svg={svg} alt="Design preview" />
        <Typography variant="body2" color="textSecondary" sx={{ my: 2 }}>Copies you already printed keep working. Download the code again to use the new design.</Typography>
        <ErrorNotice error={save.error} />
        <Button variant="contained" fullWidth disabled={save.isPending || !!designProblem(design)} onClick={() => save.mutate()}>Save design</Button>
      </Paper>
    </Box>
  );
}

function HistoryTab({ id }: { id: number }) {
  return (
    <QueryBoundary query={useDestinations(id, true)}>
      {(rows) => (
        <Paper variant="outlined" sx={{ borderRadius: 2, overflowX: 'auto' }}>
          <Table size="small">
            <TableHead><TableRow><TableCell>Version</TableCell><TableCell>Link</TableCell><TableCell>From</TableCell><TableCell>Until</TableCell><TableCell>Changed by</TableCell><TableCell>Reason</TableCell></TableRow></TableHead>
            <TableBody>
              {rows.map((d) => (
                <TableRow key={d.version}>
                  <TableCell>{d.version}</TableCell>
                  <TableCell sx={{ overflowWrap: 'anywhere', minWidth: 220 }}>{d.url}</TableCell>
                  <TableCell>{formatDateTime(d.effectiveFrom)}</TableCell>
                  <TableCell>{d.isCurrent ? <StatusChip status="active" label="Current" /> : formatDateTime(d.effectiveTo)}</TableCell>
                  <TableCell>{d.changedBy ?? '—'}</TableCell>
                  <TableCell>{d.reason ?? '—'}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Paper>
      )}
    </QueryBoundary>
  );
}

function EditDrawer({ code, onClose }: { code: QrCodeDetail; onClose: () => void }) {
  const [name, setName] = useState(code.name);
  const [branchId, setBranchId] = useState(code.branchId);
  const [tags, setTags] = useState(code.tags);
  const save = useSave({ save: () => qrCodesApi.update(code.id, { name, branchId, tags }), refresh: ['qr-codes'], success: 'Saved.', onDone: onClose });
  return (
    <FormDrawer open title="Edit details" onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending}>
      <ErrorNotice error={save.error} />
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}>
        <TextField label="Name" required value={name} onChange={(e) => setName(e.target.value)} slotProps={{ htmlInput: { maxLength: 200 } }} />
        <BranchSelect value={branchId} onChange={setBranchId} />
        <TagInput value={tags} onChange={setTags} />
      </Box>
    </FormDrawer>
  );
}
