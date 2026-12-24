'use client';

import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import { Alert, Box, Button, IconButton, Paper, Tooltip, Typography } from '@mui/material';
import { useId, useState } from 'react';
import { RowActions } from '../../../shared/components/RowActions/RowActions';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import { useNotify } from '../../../shared/hooks/useNotify';
import { useSave } from '../../../shared/hooks/useSave';
import { formatDate, formatDateTime, formatNumber } from '../../../shared/utils/format';
import { brandingApi } from '../api';
import type { CustomDomain, DnsRecord } from '../api';
import { domainState } from '../rules';

const REFRESH = ['domains', 'branding'];

export function DomainCard({ domain, standardHost }: { domain: CustomDomain; standardHost: string }) {
  const needsWork = domain.status !== 'verified' || !!domain.failingSince;
  const [open, setOpen] = useState(needsWork);
  const recordsId = useId();
  const notify = useNotify();
  const check = useSave({ save: () => brandingApi.checkDomain(domain.id), refresh: REFRESH, onDone: (r) => { if (r.problem) setOpen(true); else notify.success(`${domain.name} passed the check.`); } });
  const retire = useSave({ save: (retired: boolean) => brandingApi.setRetired(domain.id, retired), refresh: REFRESH });
  const remove = useSave({ save: () => brandingApi.removeDomain(domain.id), refresh: REFRESH });
  const state = domainState(domain);
  const codes = `${formatNumber(domain.codeCount)} ${domain.codeCount === 1 ? 'code' : 'codes'}`;

  return (
    <Paper variant="outlined" component="section" aria-label={domain.name} sx={{ p: { xs: 2, md: 3 }, borderRadius: 2 }}>
      <Box sx={{ display: 'flex', gap: 1.5, alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap' }}>
        <Box sx={{ minWidth: 0 }}>
          <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', flexWrap: 'wrap' }}>
            <Typography component="h2" sx={{ fontWeight: 700, overflowWrap: 'anywhere' }}>{domain.name}</Typography>
            <StatusChip status={state.chip} label={state.label} />
            {domain.isDefault ? <StatusChip status="default" label="New codes" /> : null}
          </Box>
          <Typography variant="body2" color="textSecondary">{domain.codeCount ? `Printed in ${codes}` : 'No codes yet'}{domain.lastCheckedAt ? ` · Checked ${formatDateTime(domain.lastCheckedAt)}` : ''}</Typography>
        </Box>
        <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', flexWrap: 'wrap' }}>
          <Button variant={needsWork ? 'contained' : 'outlined'} size="small" disabled={check.isPending} onClick={() => check.mutate()}>{check.isPending ? 'Checking…' : 'Check now'}</Button>
          <RowActions row={domain} actions={[
            { label: 'Retire', color: 'warning', hidden: (d) => d.isRetired || d.status !== 'verified', onClick: () => retire.mutateAsync(true), successMessage: 'Domain retired.', confirm: { title: 'Retire this domain?', message: 'New codes stop using it. Codes you already printed keep working, so keep its DNS records.' } },
            { label: 'Use again', hidden: (d) => !d.isRetired, onClick: () => retire.mutateAsync(false), successMessage: 'You can choose the domain for new codes again.' },
            { label: 'Remove', color: 'error', hidden: (d) => d.codeCount > 0, onClick: () => remove.mutateAsync(), successMessage: 'Domain removed.', confirm: { title: 'Remove this domain?', message: 'No code uses it. You can delete its DNS records afterwards.' } },
          ]} />
        </Box>
      </Box>

      <Box sx={{ mt: 2 }}>
        <ErrorNotice error={check.error} />
        {check.data?.problem ? <Alert severity="warning" sx={{ mb: 2 }}>{check.data.problem}</Alert> : null}
        {domain.status === 'revoked' ? <Alert severity="error" sx={{ mb: 2 }}>Another organization proved that it controls this domain now. Codes printed with it no longer work there; the same codes still work at {standardHost}.</Alert> : null}
        {domain.failingSince ? <Alert severity="error" sx={{ mb: 2 }}>A DNS record has been missing since {formatDate(domain.failingSince)}. We have not switched anything off, but people may not reach {codes === '0 codes' ? 'codes on this domain' : `the ${codes} printed with it`}. Put the records below back.</Alert> : null}
        {domain.status === 'verified' && !domain.failingSince ? <Typography variant="body2" color="textSecondary">We set up HTTPS after the DNS check has passed. Open https://{domain.name}/healthz: when it says “ok”, the domain is ready to print.</Typography> : null}
        <Button size="small" onClick={() => setOpen(!open)} aria-expanded={open} aria-controls={recordsId} sx={{ mt: 1 }}>{open ? 'Hide DNS records' : 'Show DNS records'}</Button>
        <Box id={recordsId} hidden={!open}>
          <Typography variant="body2" color="textSecondary" sx={{ my: 1 }}>Add both records where you manage your domain. Some providers want only the part of the name before your main domain. Turn off any proxy option for the CNAME record.</Typography>
          {domain.records.map((r) => <RecordRow key={r.type} record={r} />)}
        </Box>
      </Box>
    </Paper>
  );
}

function RecordRow({ record }: { record: DnsRecord }) {
  return (
    <Box sx={{ borderTop: '1px solid', borderColor: 'divider', py: 1.5, display: 'grid', gap: 1, gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: '130px minmax(0, 2fr) minmax(0, 3fr)' }, alignItems: 'start' }}>
      <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', flexWrap: 'wrap' }}>
        <Typography sx={{ fontWeight: 600 }}>{record.type}</Typography>
        <StatusChip status={record.found === null ? 'unknown' : record.found ? 'active' : 'failed'} label={record.found === null ? 'Not checked' : record.found ? 'Found' : 'Not found'} />
      </Box>
      <Copyable label="Name" text={record.name} />
      <Copyable label="Value" text={record.value} />
    </Box>
  );
}

function Copyable({ label, text }: { label: string; text: string }) {
  const notify = useNotify();
  const copy = () => navigator.clipboard.writeText(text).then(() => notify.success('Copied.'), () => notify.error('Your browser blocked copying. Select the text and copy it.'));
  return (
    <Box sx={{ minWidth: 0 }}>
      <Typography variant="caption" color="textSecondary">{label}</Typography>
      <Box sx={{ display: 'flex', alignItems: 'flex-start', gap: 0.5 }}>
        <Typography component="code" variant="body2" sx={{ fontFamily: 'monospace', overflowWrap: 'anywhere', minWidth: 0 }}>{text}</Typography>
        <Tooltip title="Copy"><IconButton size="small" aria-label={`Copy ${label.toLowerCase()}`} onClick={() => void copy()}><ContentCopyIcon sx={{ fontSize: 16 }} /></IconButton></Tooltip>
      </Box>
    </Box>
  );
}
