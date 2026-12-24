'use client';

import CheckIcon from '@mui/icons-material/Check';
import { Box, Button, Paper, ToggleButton, ToggleButtonGroup, Typography } from '@mui/material';
import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { usePermission } from '../../../core/auth';
import { ConfirmDialog } from '../../../shared/components/ConfirmDialog/ConfirmDialog';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { QueryBoundary } from '../../../shared/components/QueryBoundary/QueryBoundary';
import { RowActions } from '../../../shared/components/RowActions/RowActions';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import { useSave } from '../../../shared/hooks/useSave';
import { formatDate, formatMoney, formatNumber } from '../../../shared/utils/format';
import { UnpaidInvoiceNotice } from '../components/UnpaidInvoiceNotice';
import { useOnlinePayment } from '../useOnlinePayment';
import { billingApi, useInvoices, usePlans, useSubscription } from '../api';
import type { BillingCycle, Plan } from '../api';

const FEATURES: Record<string, string> = { analytics: 'Scan analytics', campaigns: 'Campaigns', branches: 'Branches', team_members: 'Team members and roles', bulk_generation: 'Bulk generation', api_access: 'API access', code_rules: 'Schedules, passwords and visitor rules', webhooks: 'Webhooks', custom_domain: 'Custom domains', white_label: 'Your own branding', advanced_audit: 'Extended audit log' };

export function planFeatures(plan: Plan): string[] {
  const limit = (code: string) => plan.entitlements.find((e) => e.feature === code && e.enabled);
  const dynamic = limit('dynamic_qr_limit');
  const scans = limit('monthly_scan_limit');
  return [
    'Unlimited static QR codes',
    ...(dynamic ? [dynamic.limit === null ? 'Unlimited dynamic QR codes' : `${formatNumber(dynamic.limit)} dynamic QR codes`] : []),
    ...(scans?.limit ? [`${formatNumber(scans.limit)} scans a month`] : []),
    ...Object.entries(FEATURES).filter(([code]) => limit(code)).map(([, label]) => label),
  ];
}

export function BillingPage() {
  const canManage = usePermission('billing.manage');
  const [cycle, setCycle] = useState<BillingCycle>('monthly');
  const [choice, setChoice] = useState<Plan | null>(null);
  const [cancelling, setCancelling] = useState(false);
  const subscription = useSubscription();
  const plans = usePlans();
  const client = useQueryClient();
  const online = useOnlinePayment();
  const waiting = online.status?.kind === 'processing' ? online.status.invoiceId : null;
  const invoices = useInvoices(waiting === null ? false : 5000);
  const arrived = waiting !== null && invoices.data?.some((i) => i.id === waiting && i.status === 'paid');
  // The invoice list is polled; the plan is loaded again once the payment is in.
  useEffect(() => { if (arrived) void client.invalidateQueries({ queryKey: ['billing', 'subscription'] }); }, [arrived, client]);
  const unpaid = invoices.data?.find((i) => i.status === 'issued' || i.status === 'overdue');
  const checkout = useSave({ save: (plan: Plan) => billingApi.checkout(plan.code, cycle), refresh: ['billing'], success: 'Invoice created.', onDone: () => setChoice(null) });
  const cancel = useSave({ save: () => billingApi.cancel(), refresh: ['billing', 'dashboard'], success: 'The plan won’t renew.', onDone: () => setCancelling(false) });
  const voidInvoice = useSave({ save: (id: number) => billingApi.voidInvoice(id), refresh: ['billing'] });
  const price = (p: Plan) => (cycle === 'yearly' ? p.annualPrice : p.monthlyPrice);

  return (
    <>
      <PageHeader title="Billing" />
      {unpaid ? <UnpaidInvoiceNotice invoice={unpaid} status={online.status?.invoiceId === unpaid.id ? online.status : null} canManage={canManage} onPay={() => void online.pay(unpaid)} /> : null}
      <QueryBoundary query={subscription}>
        {(s) => (
          <Paper variant="outlined" sx={{ p: 2.5, borderRadius: 2, mb: 3, display: 'flex', flexWrap: 'wrap', gap: 2, justifyContent: 'space-between', alignItems: 'center' }}>
            <Box>
              <Box sx={{ display: 'flex', gap: 1, alignItems: 'center' }}><Typography variant="h5" component="h2">{s.planName} plan</Typography><StatusChip status={s.status} /></Box>
              <Typography variant="body2" color="textSecondary" sx={{ mt: 0.5 }}>
                {s.currentPeriodEnd ? (s.cancelsAtPeriodEnd ? `Ends on ${formatDate(s.currentPeriodEnd)}. After that you are on the Free plan.` : `Paid until ${formatDate(s.currentPeriodEnd)}. Paid features stay on until ${formatDate(s.accessEndsAt)}.`) : 'Free, with no end date.'} Printed codes keep working on every plan.
              </Typography>
            </Box>
            {canManage && s.currentPeriodEnd && !s.cancelsAtPeriodEnd ? <Button color="error" onClick={() => setCancelling(true)}>Cancel plan</Button> : null}
          </Paper>
        )}
      </QueryBoundary>

      <Box sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', mb: 1.5, gap: 2, flexWrap: 'wrap' }}>
        <Typography variant="h5" component="h2">Plans</Typography>
        <ToggleButtonGroup exclusive size="small" aria-label="Billing period" value={cycle} onChange={(_, v: BillingCycle | null) => v && setCycle(v)}><ToggleButton value="monthly" sx={{ textTransform: 'none' }}>Monthly</ToggleButton><ToggleButton value="yearly" sx={{ textTransform: 'none' }}>Yearly</ToggleButton></ToggleButtonGroup>
      </Box>
      <QueryBoundary query={plans}>
        {(all) => (
          <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: 'repeat(auto-fit, minmax(184px, 1fr))', mb: 4 }}>
            {all.map((p) => {
              const current = p.code === subscription.data?.planCode;
              return (
                <Paper key={p.code} variant="outlined" sx={{ p: 2.5, borderRadius: 2, display: 'flex', flexDirection: 'column', borderColor: current ? 'primary.main' : undefined }}>
                  <Typography variant="h6" component="h3">{p.name}</Typography>
                  <Typography sx={{ fontSize: '1.375rem', fontWeight: 700, mt: 0.5 }}>{p.selfService || p.code === 'FREE' ? formatMoney(price(p), p.currency) : 'Custom'}{p.selfService ? <Typography component="span" variant="body2" color="textSecondary"> {cycle === 'yearly' ? 'a year' : 'a month'}</Typography> : null}</Typography>
                  <Box component="ul" sx={{ listStyle: 'none', p: 0, my: 2, display: 'grid', gap: 0.75, flexGrow: 1, alignContent: 'start' }}>
                    {planFeatures(p).map((f) => <Typography component="li" variant="body2" key={f} sx={{ display: 'flex', gap: 1 }}><CheckIcon color="primary" sx={{ fontSize: 18, mt: 0.125 }} />{f}</Typography>)}
                  </Box>
                  {p.selfService ? <Button variant={current ? 'outlined' : 'contained'} disabled={!canManage || !!unpaid} onClick={() => setChoice(p)}>{current ? 'Renew' : `Choose ${p.name}`}</Button> : <Typography variant="body2" color="textSecondary">{p.code === 'FREE' ? (current ? 'Your plan' : 'Always available') : 'Contact us for a quote'}</Typography>}
                </Paper>
              );
            })}
          </Box>
        )}
      </QueryBoundary>

      <Typography variant="h5" component="h2" sx={{ mb: 1.5 }}>Invoices</Typography>
      <DataTable rows={invoices.data ?? []} loading={invoices.isLoading} error={invoices.error} onRetry={() => void invoices.refetch()} getRowKey={(i) => i.id} exportFileName="invoices" emptyTitle="No invoices yet" emptyDescription="Invoices appear here when you choose a plan." columns={[
        { id: 'number', label: 'Invoice', exportValue: (i) => i.number, render: (i) => i.number }, { id: 'date', label: 'Date', exportValue: (i) => i.date, render: (i) => formatDate(i.date) },
        { id: 'description', label: 'For', exportValue: (i) => i.description, render: (i) => i.description },
        { id: 'tax', label: 'Tax', align: 'right', exportValue: (i) => i.taxAmount, render: (i) => formatMoney(i.taxAmount, i.currency) }, { id: 'total', label: 'Total', align: 'right', exportValue: (i) => i.total, render: (i) => formatMoney(i.total, i.currency) },
        { id: 'status', label: 'Status', exportValue: (i) => i.status, render: (i) => <><StatusChip status={i.status} label={i.status === 'issued' ? 'Unpaid' : i.status === 'void' ? 'Cancelled' : undefined} />{i.paymentInReview ? <Typography variant="body2" color="textSecondary">Payment being checked</Typography> : null}</> },
        { id: 'refunded', label: 'Refunded', align: 'right', exportValue: (i) => i.refundedAmount, render: (i) => (i.refundedAmount > 0 ? formatMoney(i.refundedAmount, i.currency) : '—') },
        { id: 'actions', label: 'Actions', align: 'right', render: (i) => <RowActions row={i} actions={[{ label: 'Cancel invoice', permission: 'billing.manage', color: 'error', hidden: (x) => x.status !== 'issued' && x.status !== 'overdue', onClick: (x) => voidInvoice.mutateAsync(x.id), successMessage: 'Invoice cancelled.', confirm: { title: 'Cancel this invoice?', message: 'Do this only if you have not paid it. A payment that arrives later has to be refunded.', confirmLabel: 'Cancel invoice' } }]} /> },
      ]} />

      {choice ? (
        <ConfirmDialog open title={`Get an invoice for ${choice.name}?`} confirmLabel="Create invoice" loading={checkout.isPending} onCancel={() => { setChoice(null); checkout.reset(); }} onConfirm={() => checkout.mutate(choice)}
          message={<><ErrorNotice error={checkout.error} />{formatMoney(price(choice), choice.currency)} for one {cycle === 'yearly' ? 'year' : 'month'}. The plan starts when we confirm your payment.</>} />
      ) : null}
      <ConfirmDialog open={cancelling} danger title="Cancel the plan?" confirmLabel="Cancel plan" cancelLabel="Keep plan" loading={cancel.isPending} onCancel={() => setCancelling(false)} onConfirm={() => cancel.mutate()}
        message={<><ErrorNotice error={cancel.error} />You keep it until {formatDate(subscription.data?.currentPeriodEnd)}. Your dynamic codes keep working after that, but you can’t create new ones on the Free plan.</>} />
    </>
  );
}
