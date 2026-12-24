import { Box, TextField } from '@mui/material';
import { useState } from 'react';
import { FormDrawer } from '../../shared/components/FormDrawer/FormDrawer';
import { ErrorNotice } from '../../shared/components/PlanNotice/PlanNotice';
import { useSave } from '../../shared/hooks/useSave';
import { toDateInput } from '../../shared/utils/format';
import { BranchSelect } from '../qr-codes/components/AssignmentFields';
import { campaignsApi } from './api';
import type { Campaign } from './api';

/** The end day is included: it is stored as the last moment of that day. */
const startOf = (day: string) => (day ? new Date(`${day}T00:00:00`).toISOString() : null);
const endOf = (day: string) => (day ? new Date(`${day}T23:59:59`).toISOString() : null);
const dayOf = (value: string | null | undefined) => (value ? toDateInput(new Date(value)) : '');

export function CampaignForm({ campaign, onClose }: { campaign: Campaign | null; onClose: () => void }) {
  const [form, setForm] = useState({ name: campaign?.name ?? '', code: campaign?.code ?? '', description: campaign?.description ?? '', from: dayOf(campaign?.startsAt), to: dayOf(campaign?.endsAt) });
  const [branchId, setBranchId] = useState(campaign?.branchId ?? null);
  const save = useSave({
    save: () => campaignsApi.save(campaign?.id ?? null, { name: form.name, code: form.code || null, description: form.description || null, branchId, startsAt: startOf(form.from), endsAt: endOf(form.to) }),
    refresh: ['campaigns', 'dashboard'], success: campaign ? 'Campaign saved.' : 'Campaign created.', onDone: onClose,
  });
  const field = (key: keyof typeof form) => ({ value: form[key], onChange: (e: { target: { value: string } }) => setForm({ ...form, [key]: e.target.value }) });
  return (
    <FormDrawer open title={campaign ? 'Edit campaign' : 'New campaign'} onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending}>
      <ErrorNotice error={save.error} />
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}>
        <TextField label="Name" required {...field('name')} slotProps={{ htmlInput: { maxLength: 200 } }} />
        <TextField label="Code" helperText="Optional short code for your own records, e.g. DIWALI26" {...field('code')} slotProps={{ htmlInput: { maxLength: 80 } }} />
        <TextField label="Description" multiline minRows={3} {...field('description')} slotProps={{ htmlInput: { maxLength: 2000 } }} />
        <Box sx={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 2 }}>
          <TextField type="date" label="Starts" {...field('from')} slotProps={{ inputLabel: { shrink: true } }} />
          <TextField type="date" label="Ends" {...field('to')} slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: form.from || undefined } }} />
        </Box>
        <BranchSelect value={branchId} onChange={setBranchId} />
      </Box>
    </FormDrawer>
  );
}
