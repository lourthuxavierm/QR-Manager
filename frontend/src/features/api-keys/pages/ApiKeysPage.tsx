'use client';

import { Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, FormGroup, MenuItem, Tab, Tabs, TextField, Typography } from '@mui/material';
import { useState } from 'react';
import { api } from '../../../core/api';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { RowActions } from '../../../shared/components/RowActions/RowActions';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import { useNotify } from '../../../shared/hooks/useNotify';
import { useSave } from '../../../shared/hooks/useSave';
import { formatDate, formatDateTime } from '../../../shared/utils/format';
import { useApiKeys } from '../api';
import type { ApiKey } from '../api';
import { UsageReport } from '../components/UsageReport';

const SCOPES: Record<string, string> = { 'qr.view': 'Read QR codes', 'qr.create': 'Create QR codes', 'qr.update': 'Change QR codes and destinations', 'qr.archive': 'Archive QR codes', 'analytics.view': 'Read analytics', 'campaign.view': 'Read campaigns' };
const stateOf = (k: ApiKey) => (k.revokedAt ? 'revoked' : k.expiresAt && new Date(k.expiresAt) < new Date() ? 'expired' : 'active');

export function ApiKeysPage() {
  const [tab, setTab] = useState('keys');
  const [creating, setCreating] = useState(false);
  const [secret, setSecret] = useState<string | null>(null);
  const { data, isLoading, error, refetch } = useApiKeys();
  const revoke = useSave({ save: (id: number) => api.delete(`/api-keys/${id}`), refresh: ['api-keys'] });
  return (
    <>
      <PageHeader title="API keys" description={<>Create and read QR codes from your own systems. Send the key in the <code>X-Api-Key</code> header.</>} actions={<Button variant="contained" onClick={() => setCreating(true)}>New API key</Button>} />
      <Tabs value={tab} onChange={(_, v: string) => setTab(v)} sx={{ mb: 3, borderBottom: 1, borderColor: 'divider' }}><Tab value="keys" label="Keys" /><Tab value="usage" label="Usage" /></Tabs>
      {tab === 'usage' ? <UsageReport /> : <DataTable rows={data ?? []} loading={isLoading} error={error} onRetry={() => void refetch()} getRowKey={(k) => k.id} exportable={false} emptyTitle="No API keys yet" emptyDescription="Create one for each system that needs access." columns={[
        { id: 'name', label: 'Name', render: (k) => <><Typography variant="body2" sx={{ fontWeight: 600 }}>{k.name}</Typography><Typography variant="body2" color="textSecondary">qrm_{k.prefix}…</Typography></> },
        { id: 'scopes', label: 'Can', render: (k) => k.scopes.map((s) => SCOPES[s] ?? s).join(', ') }, { id: 'state', label: 'Status', render: (k) => <StatusChip status={stateOf(k)} /> },
        { id: 'used', label: 'Last used', render: (k) => (k.lastUsedAt ? formatDateTime(k.lastUsedAt) : 'Never') }, { id: 'expires', label: 'Expires', render: (k) => formatDate(k.expiresAt) },
        { id: 'actions', label: 'Actions', align: 'right', render: (k) => <RowActions row={k} actions={[{ label: 'Revoke', color: 'error', hidden: (x) => stateOf(x) !== 'active', onClick: (x) => revoke.mutateAsync(x.id), successMessage: 'API key revoked.', confirm: { title: 'Revoke this key?', message: 'Systems that use it stop working at once. This can’t be undone.' } }]} /> },
      ]} />}
      {creating ? <CreateKey onClose={() => setCreating(false)} onCreated={(s) => { setCreating(false); setSecret(s); }} /> : null}
      {secret ? <SecretDialog secret={secret} onClose={() => setSecret(null)} /> : null}
    </>
  );
}

function CreateKey({ onClose, onCreated }: { onClose: () => void; onCreated: (secret: string) => void }) {
  const [name, setName] = useState('');
  const [scopes, setScopes] = useState(['qr.view']);
  const [days, setDays] = useState(90);
  const save = useSave({ save: () => api.post<{ secret: string }>('/api-keys', { name, scopes, expiresInDays: days }), refresh: ['api-keys'], onDone: (r) => onCreated(r.secret) });
  return (
    <FormDrawer open title="New API key" submitLabel="Create key" onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending} submitDisabled={!scopes.length}>
      <ErrorNotice error={save.error} />
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}>
        <TextField label="Name" required placeholder="Website" value={name} onChange={(e) => setName(e.target.value)} slotProps={{ htmlInput: { maxLength: 120 } }} />
        <TextField select label="Expires after" value={days} onChange={(e) => setDays(Number(e.target.value))}>{[30, 90, 180, 365].map((d) => <MenuItem key={d} value={d}>{d} days</MenuItem>)}</TextField>
        <FormGroup role="group" aria-label="Allowed to">{Object.entries(SCOPES).map(([code, label]) => <FormControlLabel key={code} label={label} control={<Checkbox size="small" checked={scopes.includes(code)} onChange={() => setScopes(scopes.includes(code) ? scopes.filter((s) => s !== code) : [...scopes, code])} />} />)}</FormGroup>
      </Box>
    </FormDrawer>
  );
}

function SecretDialog({ secret, onClose }: { secret: string; onClose: () => void }) {
  const notify = useNotify();
  const copy = () => navigator.clipboard.writeText(secret).then(() => notify.success('Copied.'), () => notify.error('Your browser blocked copying. Select the key and copy it.'));
  return (
    <Dialog open maxWidth="sm" fullWidth aria-labelledby="secret-title">
      <DialogTitle id="secret-title">Copy your API key</DialogTitle>
      <DialogContent><Alert severity="warning" sx={{ mb: 2 }}>This is the only time we show it. Keep it on your server, never in a web page or app.</Alert><TextField fullWidth multiline value={secret} slotProps={{ htmlInput: { readOnly: true, 'aria-label': 'API key', style: { fontFamily: 'monospace' } } }} /></DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}><Button onClick={() => void copy()}>Copy</Button><Button variant="contained" onClick={onClose}>I have saved it</Button></DialogActions>
    </Dialog>
  );
}
