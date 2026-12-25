import { Alert, Box, MenuItem, TextField, Typography } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { api } from '../../../core/api';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { useNotify } from '../../../shared/hooks/useNotify';
import { useSave } from '../../../shared/hooks/useSave';
import { formatDate, toDateInput } from '../../../shared/utils/format';
import type { Plan } from '../../billing/api';

export interface Customer { id: number; name: string; ownerEmail: string | null; planCode: string; planName: string; status: string; paidUntil: string | null; cancelsAtPeriodEnd: boolean; unpaidInvoice: { id: number; number: string; total: number; currency: string } | null; createdAt: string }

const daysFromNow = (days: number) => { const day = new Date(); day.setDate(day.getDate() + days); return toDateInput(day); };

export function AssignPlanForm({ customer, onClose }: { customer: Customer; onClose: () => void }) {
  const plans = useQuery({ queryKey: ['platform', 'plans'], queryFn: () => api.get<Plan[]>('/platform/plans') });
  const paid = (plans.data ?? []).filter((p) => p.code !== 'FREE');
  const [chosen, setPlanCode] = useState<string | null>(null);
  const [price, setPrice] = useState('');
  const [endDate, setEndDate] = useState('');
  // Plans without a list price can only be assigned here.
  const planCode = chosen ?? (paid.find((p) => !p.selfService) ?? paid[0])?.code ?? '';
  const plan = paid.find((p) => p.code === planCode);
  const notify = useNotify();
  const save = useSave({
    save: () => api.post<{ emailedTo: number }>(`/platform/customers/${customer.id}/plan`, { planCode, price: Number(price), endDate }), refresh: ['platform', 'billing'],
    onDone: ({ emailedTo }) => {
      if (emailedTo) notify.success('Invoice created and emailed to the customer.');
      else notify.warning('Invoice created, but the email could not be sent. Tell the customer yourself.');
      onClose();
    },
  });
  return (
    <FormDrawer open title="Assign plan" submitLabel="Create invoice" onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending}>
      <ErrorNotice error={save.error ?? plans.error} />
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}>
        <Typography sx={{ overflowWrap: 'anywhere' }}>{customer.name}{customer.ownerEmail ? ` (${customer.ownerEmail})` : ''} is on the {customer.planName} plan{customer.paidUntil ? `, paid until ${formatDate(customer.paidUntil)}` : ''}.</Typography>
        <TextField select label="Plan" required value={planCode} onChange={(e) => setPlanCode(e.target.value)}>{paid.map((p) => <MenuItem key={p.code} value={p.code}>{p.name}</MenuItem>)}</TextField>
        <TextField type="number" label={`Agreed price${plan ? ` (${plan.currency})` : ''}`} required value={price} onChange={(e) => setPrice(e.target.value)} helperText="For the whole time until the end date, before tax." slotProps={{ htmlInput: { min: 1, max: 100_000_000, step: 0.01 } }} />
        <TextField type="date" label="End date" required value={endDate} onChange={(e) => setEndDate(e.target.value)} helperText="The last day of the plan. It must be more than 7 days away, because the customer has 7 days to pay." slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: daysFromNow(8) } }} />
        {customer.paidUntil && planCode !== customer.planCode ? <Alert severity="warning">When this invoice is paid, it replaces the {customer.planName} plan at once. The time left on {customer.planName} is lost, so take it into account in the price.</Alert> : null}
        <Alert severity="info">The owner and everyone who manages billing get the invoice by email. The plan starts when it is paid.</Alert>
      </Box>
    </FormDrawer>
  );
}
