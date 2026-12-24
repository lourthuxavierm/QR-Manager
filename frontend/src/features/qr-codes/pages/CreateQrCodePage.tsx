'use client';

import { Alert, Box, Button, MenuItem, Paper, Radio, TextField, Typography } from '@mui/material';
import NextLink from 'next/link';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import type { ReactNode } from 'react';
import { usePermission } from '../../../core/auth';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { useSave } from '../../../shared/hooks/useSave';
import { useSubscription } from '../../billing/api';
import { useWorkspace } from '../../branding/api';
import { useCampaigns } from '../../campaigns/api';
import { useTemplates } from '../../templates/api';
import { qrCodesApi } from '../api';
import { BranchSelect, TagInput } from '../components/AssignmentFields';
import { DesignEditor } from '../components/DesignEditor';
import { QrImage, useQrSvg } from '../components/QrPreview';
import { CONTENT_TYPES, defaultFields } from '../contentFields';
import { designProblem } from '../qrRenderer';
import { DEFAULT_DESIGN } from '../types';
import type { CreateQrCodeRequest, QrDesign, QrFields, QrMode, QrType } from '../types';

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <Paper variant="outlined" component="section" sx={{ p: { xs: 2, md: 3 }, borderRadius: 2 }}>
      <Typography variant="h5" component="h2" sx={{ mb: 2 }}>{title}</Typography>
      {children}
    </Paper>
  );
}

const MODES: { value: QrMode; title: string; text: string }[] = [
  { value: 'static', title: 'Static', text: 'The content is inside the code. Free, works forever, can’t be changed or tracked.' },
  { value: 'dynamic', title: 'Dynamic', text: 'The code holds a short link. Change where it goes after printing, pause it and count scans.' },
];

export function CreateQrCodePage() {
  const router = useRouter();
  const [type, setType] = useState<QrType>('url');
  const [mode, setMode] = useState<QrMode>('static');
  const [fields, setFields] = useState<QrFields>({});
  const [name, setName] = useState('');
  const [design, setDesign] = useState<QrDesign>(DEFAULT_DESIGN);
  const [branchId, setBranchId] = useState<number | null>(null);
  const [tags, setTags] = useState<string[]>([]);
  const [campaignId, setCampaignId] = useState<number | null>(null);
  const { data: templates } = useTemplates(usePermission('template.view'));
  const { data: subscription } = useSubscription(usePermission('billing.view'));
  const { data: campaigns } = useCampaigns({ pageNumber: 1, pageSize: 100 }, usePermission('campaign.manage'));
  const { data: workspace } = useWorkspace();

  const content = CONTENT_TYPES[type];
  const limit = subscription?.entitlements.find((e) => e.feature === 'dynamic_qr_limit');
  const dynamicUnavailable = !!subscription && !limit?.enabled;
  const left = limit?.enabled && limit.limit !== null && subscription ? Math.max(limit.limit - subscription.dynamicCodesUsed, 0) : null;
  // A stand-in of typical length: the server builds the real content, and a short link exists only after saving.
  const svg = useQrSvg(mode === 'dynamic' ? `${workspace?.shortLinkStart ?? 'https://qr.example.com/r/'}PREVIEW1` : Object.values(fields).join(' ').trim().slice(0, 800) || 'https://example.com', design);
  const create = useSave({
    save: (body: CreateQrCodeRequest) => qrCodesApi.create(body),
    refresh: ['qr-codes', 'dashboard', 'billing', 'campaigns'],
    success: 'QR code created.',
    onDone: (code) => router.push(`/qr-codes/${code.id}`),
  });

  const changeType = (next: QrType) => {
    setType(next);
    setFields(defaultFields(next));
    if (!CONTENT_TYPES[next].canBeDynamic) setMode('static');
  };

  return (
    <Box component="form" onSubmit={(e) => { e.preventDefault(); create.mutate({ name, type, mode, fields, branchId, tags, design, campaignId }); }}>
      <PageHeader title="Create QR code" />
      <Box sx={{ display: 'grid', gap: 3, gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: 'minmax(0, 1fr) 320px' }, alignItems: 'start' }}>
        <Box sx={{ display: 'grid', gap: 3, minWidth: 0 }}>
          <Section title="Content">
            <Box role="radiogroup" aria-label="QR type" sx={{ display: 'grid', gap: 1, gridTemplateColumns: 'repeat(auto-fill, minmax(150px, 1fr))', mb: 3 }}>
              {(Object.keys(CONTENT_TYPES) as QrType[]).map((key) => (
                <Button key={key} role="radio" aria-checked={key === type} variant="outlined" color={key === type ? 'primary' : 'inherit'} onClick={() => changeType(key)}
                  sx={{ flexDirection: 'column', alignItems: 'flex-start', textAlign: 'left', px: 1.5, py: 1, borderColor: key === type ? 'primary.main' : 'divider', bgcolor: key === type ? 'action.selected' : undefined }}>
                  <span>{CONTENT_TYPES[key].label}</span>
                  <Typography component="span" variant="caption" color="textSecondary" sx={{ lineHeight: 1.4 }}>{CONTENT_TYPES[key].hint}</Typography>
                </Button>
              ))}
            </Box>
            <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { sm: content.fields.length > 1 ? '1fr 1fr' : '1fr' } }}>
              {content.fields.map((field) => (
                <TextField key={`${type}-${field.key}`} label={field.label} required={field.required} placeholder={field.placeholder} helperText={field.helper} select={!!field.options}
                  multiline={field.multiline} minRows={field.multiline ? 3 : undefined} value={fields[field.key] ?? field.options?.[0].value ?? ''}
                  onChange={(e) => setFields({ ...fields, [field.key]: e.target.value })} sx={field.multiline ? { gridColumn: '1 / -1' } : undefined}>
                  {field.options?.map((o) => <MenuItem key={o.value} value={o.value}>{o.label}</MenuItem>)}
                </TextField>
              ))}
            </Box>
          </Section>

          {content.canBeDynamic ? (
            <Section title="Static or dynamic">
              <Box role="radiogroup" aria-label="Static or dynamic" sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: { sm: '1fr 1fr' } }}>
                {MODES.map((m) => (
                  <Box key={m.value} component="label" sx={{ display: 'flex', gap: 1, p: 1.5, border: '1px solid', borderColor: mode === m.value ? 'primary.main' : 'divider', bgcolor: mode === m.value ? 'action.selected' : undefined, borderRadius: 1, cursor: 'pointer' }}>
                    <Radio checked={mode === m.value} disabled={m.value === 'dynamic' && dynamicUnavailable} onChange={() => setMode(m.value)} name="mode" value={m.value} size="small" sx={{ p: 0.25, alignSelf: 'flex-start' }} />
                    <Box>
                      <Typography sx={{ fontWeight: 600 }}>{m.title}</Typography>
                      <Typography variant="body2" color="textSecondary">{m.text}</Typography>
                      {m.value === 'dynamic' && left !== null ? <Typography variant="body2" sx={{ mt: 0.5 }}>{left} left in your plan</Typography> : null}
                    </Box>
                  </Box>
                ))}
              </Box>
              {mode === 'dynamic' && workspace ? <Typography variant="body2" color="textSecondary" sx={{ mt: 1.5, overflowWrap: 'anywhere' }}>The link in this code starts with {workspace.shortLinkStart} and can’t change later.</Typography> : null}
              {dynamicUnavailable ? <Alert severity="info" sx={{ mt: 2 }} action={<Button color="inherit" size="small" component={NextLink} href="/billing">See plans</Button>}>Dynamic codes aren’t included in the {subscription.planName} plan.</Alert> : null}
            </Section>
          ) : null}

          <Section title="Design">
            {templates?.length ? (
              <TextField select fullWidth label="Start from a template" value="" sx={{ mb: 2.5 }} onChange={(e) => { const t = templates.find((x) => x.id === Number(e.target.value)); if (t) setDesign(t.design); }}>
                {templates.map((t) => <MenuItem key={t.id} value={t.id}>{t.name}</MenuItem>)}
              </TextField>
            ) : null}
            <DesignEditor design={design} onChange={setDesign} />
          </Section>

          <Section title="Name and filing">
            <Box sx={{ display: 'grid', gap: 2 }}>
              <TextField label="Name" required value={name} onChange={(e) => setName(e.target.value)} helperText="Only your team sees this" slotProps={{ htmlInput: { maxLength: 200 } }} />
              <BranchSelect value={branchId} onChange={setBranchId} />
              {campaigns?.items.length ? (
                <TextField select label="Campaign" value={campaignId ?? ''} onChange={(e) => setCampaignId(e.target.value === '' ? null : Number(e.target.value))} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
                  <MenuItem value="">No campaign</MenuItem>
                  {campaigns.items.map((c) => <MenuItem key={c.id} value={c.id}>{c.name}</MenuItem>)}
                </TextField>
              ) : null}
              <TagInput value={tags} onChange={setTags} />
            </Box>
          </Section>
        </Box>

        <Paper variant="outlined" component="aside" aria-label="Preview" sx={{ p: 2.5, borderRadius: 2, position: { md: 'sticky' }, top: { md: 0 } }}>
          <QrImage svg={svg} alt="Design preview" />
          <Typography variant="body2" color="textSecondary" sx={{ my: 2, textAlign: 'center' }}>Design preview. The code to print is made when you save.</Typography>
          <ErrorNotice error={create.error} />
          <Button type="submit" variant="contained" fullWidth size="large" disabled={create.isPending || !!designProblem(design)}>{create.isPending ? 'Creating…' : 'Create QR code'}</Button>
        </Paper>
      </Box>
    </Box>
  );
}
