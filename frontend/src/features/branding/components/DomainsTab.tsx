'use client';

import { Alert, Box, Button, Link, MenuItem, Paper, TextField, Typography } from '@mui/material';
import { useState } from 'react';
import { ConfirmDialog } from '../../../shared/components/ConfirmDialog/ConfirmDialog';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { QueryBoundary } from '../../../shared/components/QueryBoundary/QueryBoundary';
import { useSave } from '../../../shared/hooks/useSave';
import { brandingApi, useDomains } from '../api';
import type { DomainList } from '../api';
import { canTakeNewCodes } from '../rules';
import { DomainCard } from './DomainCard';
import { PlanInfo } from './PlanInfo';

const REFRESH = ['domains', 'branding'];

export function DomainsTab() {
  return <QueryBoundary query={useDomains()}>{(list) => <Domains list={list} />}</QueryBoundary>;
}

function Domains({ list }: { list: DomainList }) {
  const [adding, setAdding] = useState(false);
  const full = list.domains.length >= list.limit;
  return (
    <Box sx={{ display: 'grid', gap: 2, maxWidth: 900 }}>
      {list.included ? null : <PlanInfo>{list.domains.length ? 'Your plan doesn’t include custom domains any more. Printed codes keep working on them; new codes use our domain.' : 'Custom domains aren’t included in your plan.'}</PlanInfo>}
      {list.domains.length ? (
        <Alert severity="warning">
          Keep the DNS records of a domain for as long as codes printed with it are in use. Without them, people who scan those codes can’t reach your page. Every code also works at {list.standardHost}, but the domain inside a printed code can’t be changed.
        </Alert>
      ) : null}
      {list.domains.length ? <DefaultDomain list={list} /> : null}
      {list.domains.map((d) => <DomainCard key={d.id} domain={d} standardHost={list.standardHost} />)}
      {list.domains.length ? null : (
        <Paper variant="outlined" sx={{ p: 3, borderRadius: 2 }}>
          <Typography variant="h5" component="h2" sx={{ mb: 1 }}>Use your own domain</Typography>
          <Typography color="textSecondary">New dynamic codes can hold a link such as https://qr.yourshop.com/r/… instead of {list.standardHost}. You add two records where you manage your domain, and we check them.</Typography>
        </Paper>
      )}
      <Box>
        <Button variant="contained" disabled={!list.included || full} onClick={() => setAdding(true)}>Add domain</Button>
        {full ? <Typography variant="body2" color="textSecondary" sx={{ mt: 1 }}>You can connect up to {list.limit} domains.</Typography> : null}
      </Box>
      {adding ? <AddDomain onClose={() => setAdding(false)} /> : null}
    </Box>
  );
}

function AddDomain({ onClose }: { onClose: () => void }) {
  const [domain, setDomain] = useState('');
  const save = useSave({ save: () => brandingApi.addDomain(domain), refresh: REFRESH, success: 'Domain added. Now add its DNS records.', onDone: onClose });
  return (
    <FormDrawer open title="Add domain" submitLabel="Add domain" onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending}>
      <ErrorNotice error={save.error} />
      <Box sx={{ pt: 1 }}>
        <TextField label="Domain" required fullWidth placeholder="qr.yourshop.com" value={domain} onChange={(e) => setDomain(e.target.value)} helperText="Choose a subdomain that you don’t use for anything else. A short one makes a simpler code." slotProps={{ htmlInput: { maxLength: 253, autoCapitalize: 'none', spellCheck: false } }} />
      </Box>
    </FormDrawer>
  );
}

function DefaultDomain({ list }: { list: DomainList }) {
  const current = list.domains.find((d) => d.isDefault);
  const [next, setNext] = useState<number | 'standard' | null>(null);
  const save = useSave({ save: (id: number | null) => brandingApi.setDefaultDomain(id), refresh: REFRESH, success: 'New codes use this domain now.', onDone: () => setNext(null) });
  const choice = list.domains.find((d) => d.id === next);
  const name = choice?.name ?? list.standardHost;
  // The current default stays listed while its check fails, so the page shows the real setting.
  const options = list.domains.filter((d) => d.isDefault || (list.included && canTakeNewCodes(d)));
  return (
    <Paper variant="outlined" sx={{ p: { xs: 2, md: 3 }, borderRadius: 2 }}>
      <TextField select fullWidth label="Domain for new dynamic codes" value={current?.id ?? 'standard'} onChange={(e) => setNext(e.target.value === 'standard' ? 'standard' : Number(e.target.value))}
        helperText={current && (current.failingSince || !list.included) ? `For now, new codes use ${list.standardHost}.` : 'Codes you already created keep their domain.'}>
        <MenuItem value="standard">{list.standardHost} (standard)</MenuItem>
        {options.map((d) => <MenuItem key={d.id} value={d.id}>{d.name}</MenuItem>)}
      </TextField>
      {next !== null ? <ConfirmDialog open title={`Use ${name} for new codes?`} confirmLabel="Use this domain" loading={save.isPending}
        message={<>
          <ErrorNotice error={save.error} />
          {choice ? <>First open <Link href={`https://${choice.name}/healthz`} target="_blank" rel="noopener noreferrer">https://{choice.name}/healthz</Link>. If the page says “ok”, HTTPS is ready. If not, wait: codes printed now would show an error. </> : null}
          Codes you already created keep their domain.
        </>}
        onConfirm={() => save.mutate(choice?.id ?? null)} onCancel={() => { setNext(null); save.reset(); }} /> : null}
    </Paper>
  );
}
