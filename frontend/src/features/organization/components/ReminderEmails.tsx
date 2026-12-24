import { Box, Button, FormControlLabel, Paper, Switch, Typography } from '@mui/material';
import { useState } from 'react';
import { usePermission } from '../../../core/auth';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { QueryBoundary } from '../../../shared/components/QueryBoundary/QueryBoundary';
import { useSave } from '../../../shared/hooks/useSave';
import { organizationApi, useReminderSettings } from '../api';
import type { ReminderSettings } from '../api';

const CHOICES: { key: keyof ReminderSettings; label: string; hint: string }[] = [
  { key: 'planReminders', label: 'Plan', hint: '7 days and 1 day before the plan ends, and when it has ended. The owner always hears that a plan has ended.' },
  { key: 'invoiceReminders', label: 'Invoices', hint: '2 days before an invoice is due, and when it is overdue. The owner always hears about an overdue invoice.' },
  { key: 'scanLimitReminders', label: 'Monthly scans', hint: 'At 80% and 100% of the scans in your plan. Codes keep working above the limit.' },
  { key: 'apiKeyReminders', label: 'API keys', hint: '7 days before a key expires.' },
];

export function ReminderEmails() {
  return (
    <Box component="section" sx={{ mt: 4, maxWidth: 640 }}>
      <Typography variant="h5" component="h2">Reminder emails</Typography>
      <Typography variant="body2" color="textSecondary" sx={{ mt: 0.5, mb: 1.5 }}>Sent once each to the owner and to members who manage billing for the whole organization. API key reminders go to members who manage API keys.</Typography>
      <QueryBoundary query={useReminderSettings()}>{(settings) => <ReminderForm key={JSON.stringify(settings)} settings={settings} />}</QueryBoundary>
    </Box>
  );
}

function ReminderForm({ settings }: { settings: ReminderSettings }) {
  const canManage = usePermission('organization.manage');
  const [form, setForm] = useState(settings);
  const save = useSave({ save: () => organizationApi.updateReminders(form), refresh: ['organization'], success: 'Reminder emails saved.' });
  return (
    <Paper variant="outlined" component="form" onSubmit={(e) => { e.preventDefault(); save.mutate(); }} sx={{ p: { xs: 2, md: 3 }, borderRadius: 2 }}>
      <ErrorNotice error={save.error} />
      <Box sx={{ display: 'grid', gap: 2 }}>
        {CHOICES.map(({ key, label, hint }) => (
          <Box key={key}>
            <FormControlLabel label={label} control={<Switch checked={form[key]} disabled={!canManage} onChange={(_, on) => setForm({ ...form, [key]: on })} slotProps={{ input: { 'aria-describedby': `${key}-hint` } }} />} />
            <Typography id={`${key}-hint`} variant="body2" color="textSecondary">{hint}</Typography>
          </Box>
        ))}
        {canManage ? <Button type="submit" variant="contained" disabled={save.isPending} sx={{ justifySelf: 'start' }}>Save</Button> : null}
      </Box>
    </Paper>
  );
}
