'use client';

import { Accordion, AccordionDetails, AccordionSummary, Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, FormGroup, Switch, TextField, Typography } from '@mui/material';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import NextLink from 'next/link';
import { useState } from 'react';
import { usePermission } from '../../../core/auth';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { RowActions } from '../../../shared/components/RowActions/RowActions';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import { useNotify } from '../../../shared/hooks/useNotify';
import { useSave } from '../../../shared/hooks/useSave';
import { formatDateTime } from '../../../shared/utils/format';
import { useWebhookEvents, useWebhooks, VERIFY_EXAMPLE, webhooksApi, webhookState } from '../api';
import type { Webhook } from '../api';
import { DeliveriesDialog } from '../DeliveriesDialog';

const codeBlock = { fontFamily: 'monospace', fontSize: '0.8125rem', whiteSpace: 'pre', overflowX: 'auto', m: 0, p: 1.5, bgcolor: 'action.hover', borderRadius: 1 } as const;

export function WebhooksPage() {
  const canSeePlans = usePermission('billing.view');
  const [editing, setEditing] = useState<Webhook | 'new' | null>(null);
  const [viewing, setViewing] = useState<Webhook | null>(null);
  const [secret, setSecret] = useState<string | null>(null);
  const { data, isLoading, error, refetch } = useWebhooks();
  const refresh = ['webhooks', 'webhook-deliveries'];
  const included = data?.includedInPlan ?? true;
  const toggle = useSave({ save: (w: Webhook) => webhooksApi.update(w.id, { url: w.url, description: w.description, events: w.events, isEnabled: !w.isEnabled }), refresh });
  const test = useSave({ save: (w: Webhook) => webhooksApi.sendTest(w.id), refresh, onDone: (_, w) => setViewing(w) });
  const rotate = useSave({ save: (id: number) => webhooksApi.rotateSecret(id), refresh, onDone: (r) => setSecret(r.secret) });
  const remove = useSave({ save: (id: number) => webhooksApi.remove(id), refresh });
  return (
    <>
      <PageHeader title="Webhooks" description="Send an https request to your own system when something happens here." actions={<Button variant="contained" disabled={!included} onClick={() => setEditing('new')}>New webhook</Button>} />
      {included ? null : (
        <Alert severity="info" sx={{ mb: 2 }} action={canSeePlans ? <Button color="inherit" size="small" component={NextLink} href="/billing">See plans</Button> : undefined}>
          {data?.webhooks.length ? 'Your plan no longer includes webhooks, so nothing is sent. You can still turn webhooks off or delete them.' : 'Webhooks are not included in your plan.'}
        </Alert>
      )}
      <DataTable rows={data?.webhooks ?? []} loading={isLoading} error={error} onRetry={() => void refetch()} getRowKey={(w) => w.id} exportable={false} emptyTitle="No webhooks yet" emptyDescription="Add the address of a system that should hear about changes, such as your CRM." columns={[
        { id: 'url', label: 'Sends to', render: (w) => <Box sx={{ minWidth: 180, maxWidth: 360, overflowWrap: 'anywhere' }}>{w.description ? <Typography variant="body2" sx={{ fontWeight: 600 }}>{w.description}</Typography> : null}<Typography variant="body2" color={w.description ? 'textSecondary' : 'textPrimary'}>{w.url}</Typography></Box> },
        { id: 'events', label: 'Events', render: (w) => (w.events.length > 2 ? `${w.events.slice(0, 2).join(', ')} and ${w.events.length - 2} more` : w.events.join(', ')) },
        { id: 'state', label: 'Status', render: (w) => {
          const state = webhookState(w, included);
          return <><StatusChip status={state.status} label={state.label} />{w.failingSince ? <Typography variant="caption" color="textSecondary" component="div" noWrap>No success since {formatDateTime(w.failingSince)}</Typography> : null}</>;
        } },
        { id: 'actions', label: 'Actions', align: 'right', render: (w) => <RowActions row={w} actions={[
          { label: 'Deliveries', onClick: setViewing },
          { label: 'Send test event', hidden: (x) => !x.isEnabled || !included, onClick: (x) => test.mutateAsync(x), successMessage: 'Test event queued.' },
          { label: 'Edit', hidden: () => !included, onClick: setEditing },
          { label: 'Turn on', hidden: (x) => x.isEnabled || !included, onClick: (x) => toggle.mutateAsync(x), successMessage: 'Webhook turned on.' },
          { label: 'Turn off', hidden: (x) => !x.isEnabled, onClick: (x) => toggle.mutateAsync(x), successMessage: 'Webhook turned off.', confirm: { title: 'Turn off this webhook?', message: 'Events that happen while it is off are not sent later.' } },
          { label: 'Replace secret', hidden: () => !included, onClick: (x) => rotate.mutateAsync(x.id), confirm: { title: 'Replace the signing secret?', message: 'You get a new secret. The old one keeps working for 24 hours, so you have time to change your system.', confirmLabel: 'Replace' } },
          { label: 'Delete', color: 'error', onClick: (x) => remove.mutateAsync(x.id), successMessage: 'Webhook deleted.', confirm: { title: 'Delete this webhook?', message: 'Its delivery history is deleted too. This can’t be undone.' } },
        ]} /> },
      ]} />
      <Accordion variant="outlined" sx={{ mt: 3 }}>
        <AccordionSummary expandIcon={<ExpandMoreIcon />}><Typography sx={{ fontWeight: 600 }}>How to check that a request is from us</Typography></AccordionSummary>
        <AccordionDetails sx={{ display: 'grid', gap: 1.5, minWidth: 0 }}>
          <Typography variant="body2">Every request has a <code>QrManager-Signature</code> header made with your signing secret. Check it before you trust the content. Example for Node.js:</Typography>
          <Box component="pre" tabIndex={0} aria-label="Example code" sx={codeBlock}>{VERIFY_EXAMPLE}</Box>
          <Typography variant="body2">Answer with a 2xx status within 10 seconds. If you don’t, we try again for about 24 hours. The same event can arrive twice, so remember the <code>id</code> of events you handled. After several days without a success we turn the webhook off and email the owner.</Typography>
        </AccordionDetails>
      </Accordion>
      {editing ? <WebhookForm webhook={editing === 'new' ? null : editing} onClose={() => setEditing(null)} onSecret={setSecret} /> : null}
      {viewing ? <DeliveriesDialog webhook={viewing} canSend={included && viewing.isEnabled} onClose={() => setViewing(null)} /> : null}
      {secret ? <SecretDialog secret={secret} onClose={() => setSecret(null)} /> : null}
    </>
  );
}

function WebhookForm({ webhook, onClose, onSecret }: { webhook: Webhook | null; onClose: () => void; onSecret: (secret: string) => void }) {
  const [url, setUrl] = useState(webhook?.url ?? '');
  const [description, setDescription] = useState(webhook?.description ?? '');
  const [events, setEvents] = useState(webhook?.events ?? ['qr_code.created']);
  const [isEnabled, setEnabled] = useState(webhook?.isEnabled ?? true);
  const list = useWebhookEvents();
  const all = list.data ?? [];
  const save = useSave({
    save: async () => {
      const body = { url, description: description || null, events, isEnabled };
      if (webhook) await webhooksApi.update(webhook.id, body);
      return webhook ? null : (await webhooksApi.create(body)).secret;
    },
    refresh: ['webhooks'], success: webhook ? 'Webhook saved.' : undefined,
    onDone: (secret) => { onClose(); if (secret) onSecret(secret); },
  });
  const everything = all.length > 0 && events.length === all.length;
  return (
    <FormDrawer open title={webhook ? 'Edit webhook' : 'New webhook'} submitLabel={webhook ? 'Save' : 'Create webhook'} onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending} submitDisabled={!events.length}>
      <ErrorNotice error={save.error ?? list.error} />
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}>
        <TextField label="Send to" required type="url" placeholder="https://example.com/webhooks/qr" helperText="A public https address" value={url} onChange={(e) => setUrl(e.target.value)} slotProps={{ htmlInput: { maxLength: 2048 } }} />
        <TextField label="Description" placeholder="CRM" value={description} onChange={(e) => setDescription(e.target.value)} slotProps={{ htmlInput: { maxLength: 160 } }} />
        {webhook ? <FormControlLabel label="On" control={<Switch checked={isEnabled} onChange={(e) => setEnabled(e.target.checked)} />} /> : null}
        <FormGroup role="group" aria-label="Events">
          <Typography variant="subtitle2" component="div">Events</Typography>
          <FormControlLabel label="All events" control={<Checkbox size="small" checked={everything} indeterminate={events.length > 0 && !everything} onChange={() => setEvents(everything ? [] : all.map((e) => e.type))} />} />
          {all.map((e) => (
            <FormControlLabel key={e.type} sx={{ alignItems: 'flex-start', ml: 0.5 }} control={<Checkbox size="small" checked={events.includes(e.type)} onChange={() => setEvents(events.includes(e.type) ? events.filter((x) => x !== e.type) : [...events, e.type])} />}
              label={<Box sx={{ pt: 0.75, minWidth: 0 }}><Typography variant="body2" sx={{ fontFamily: 'monospace', overflowWrap: 'anywhere' }}>{e.type}</Typography><Typography variant="caption" color="textSecondary" component="div">{e.description}</Typography></Box>} />
          ))}
        </FormGroup>
      </Box>
    </FormDrawer>
  );
}

function SecretDialog({ secret, onClose }: { secret: string; onClose: () => void }) {
  const notify = useNotify();
  const copy = () => navigator.clipboard.writeText(secret).then(() => notify.success('Copied.'), () => notify.error('Your browser blocked copying. Select the secret and copy it.'));
  return (
    <Dialog open maxWidth="sm" fullWidth aria-labelledby="webhook-secret-title">
      <DialogTitle id="webhook-secret-title">Copy your signing secret</DialogTitle>
      <DialogContent><Alert severity="warning" sx={{ mb: 2 }}>This is the only time we show it. Your server needs it to check that a request is from us.</Alert><TextField fullWidth multiline value={secret} slotProps={{ htmlInput: { readOnly: true, 'aria-label': 'Signing secret', style: { fontFamily: 'monospace' } } }} /></DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}><Button onClick={() => void copy()}>Copy</Button><Button variant="contained" onClick={onClose}>I have saved it</Button></DialogActions>
    </Dialog>
  );
}
