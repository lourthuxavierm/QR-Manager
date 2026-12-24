'use client';

import { Autocomplete, Box, Button, Paper, TextField } from '@mui/material';
import { useMemo, useState } from 'react';
import { usePermission } from '../../../core/auth';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { QueryBoundary } from '../../../shared/components/QueryBoundary/QueryBoundary';
import { useSave } from '../../../shared/hooks/useSave';
import { TwoStepRequirement } from '../components/TwoStepRequirement';
import { organizationApi, useOrganization } from '../api';
import type { Organization } from '../api';
import { ReminderEmails } from '../components/ReminderEmails';

export function OrganizationPage() {
  return <><PageHeader title="Organization profile" /><QueryBoundary query={useOrganization()}>{(o) => <><ProfileForm key={o.id} organization={o} /><TwoStepRequirement organization={o} /></>}</QueryBoundary><ReminderEmails /></>;
}

function ProfileForm({ organization }: { organization: Organization }) {
  const canManage = usePermission('organization.manage');
  const [form, setForm] = useState({ name: organization.name, legalName: organization.legalName ?? '', taxIdentifier: organization.taxIdentifier ?? '', timezone: organization.timezone });
  // Browsers list India under its old name; the stored value stays selectable.
  const zones = useMemo(() => [...new Set([organization.timezone, 'Asia/Kolkata', ...Intl.supportedValuesOf('timeZone')])], [organization.timezone]);
  const save = useSave({ save: () => organizationApi.update({ ...form, legalName: form.legalName || null, taxIdentifier: form.taxIdentifier || null }), refresh: ['organization', 'analytics', 'dashboard'], success: 'Organization saved.' });
  const field = (key: keyof typeof form) => ({ value: form[key], disabled: !canManage, onChange: (e: { target: { value: string } }) => setForm({ ...form, [key]: e.target.value }) });
  return (
    <Paper variant="outlined" component="form" onSubmit={(e) => { e.preventDefault(); save.mutate(); }} sx={{ p: { xs: 2, md: 3 }, borderRadius: 2, maxWidth: 640 }}>
      <ErrorNotice error={save.error} />
      <Box sx={{ display: 'grid', gap: 2.5 }}>
        <TextField label="Name" required {...field('name')} slotProps={{ htmlInput: { maxLength: 200 } }} />
        <TextField label="Legal name" {...field('legalName')} helperText="As on invoices, if it is different" slotProps={{ htmlInput: { maxLength: 250 } }} />
        <TextField label="GSTIN" {...field('taxIdentifier')} slotProps={{ htmlInput: { maxLength: 40 } }} />
        <Autocomplete options={zones} value={form.timezone} disableClearable disabled={!canManage} onChange={(_, timezone) => setForm({ ...form, timezone })} renderInput={(p) => <TextField {...p} label="Time zone" helperText="Scan reports start a new day at midnight here" />} />
        {canManage ? <Button type="submit" variant="contained" disabled={save.isPending} sx={{ justifySelf: 'start' }}>Save</Button> : null}
      </Box>
    </Paper>
  );
}
