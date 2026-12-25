'use client';

import { Alert, Box, TextField, Typography } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { api } from '../../../core/api';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { RowActions } from '../../../shared/components/RowActions/RowActions';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import { useSave } from '../../../shared/hooks/useSave';
import { formatDate, formatMoney, humanize } from '../../../shared/utils/format';

interface PendingPayment { paymentId: number; organizationId: number; organizationName: string; invoiceNumber: string; planName: string; billingCycle: string; amount: number; currency: string; createdAt: string; onlineGateway: string | null }
interface ReceivedPayment { paymentId: number; organizationName: string; invoiceNumber: string | null; gateway: string; reference: string | null; orderReference: string | null; amount: number; currency: string; status: string; refundedAmount: number; paidAt: string | null; reviewReason: 'invoice_paid' | 'invoice_void' | 'amount_mismatch' | null; needsReview: boolean }

const REASONS = { invoice_paid: 'The invoice was already paid', invoice_void: 'The invoice was cancelled', amount_mismatch: 'The amount is different from the invoice' };
const period = (p: PendingPayment) => (p.billingCycle === 'custom' ? 'agreed period' : p.billingCycle);
export const gatewayName = (code: string) => (code === 'MANUAL' ? 'By hand' : humanize(code.toLowerCase()));

export function PaymentsPage() {
  const [confirming, setConfirming] = useState<PendingPayment | null>(null);
  const [closing, setClosing] = useState<ReceivedPayment | null>(null);
  const received = useQuery({ queryKey: ['platform', 'payments', 'received'], queryFn: () => api.get<ReceivedPayment[]>('/platform/payments/received') });
  const flagged = received.data?.filter((p) => p.needsReview).length ?? 0;
  const { data, isLoading, error, refetch } = useQuery({ queryKey: ['platform', 'payments'], queryFn: () => api.get<PendingPayment[]>('/platform/payments') });
  return (
    <>
      <PageHeader title="Payments" description="Online payments are confirmed on their own. Confirm the others after the money has arrived: the customer’s plan starts at once." />
      {flagged ? <Alert severity="warning" sx={{ mb: 2 }}>{flagged === 1 ? 'One payment needs' : `${flagged} payments need`} a review, probably a refund. See “Received” below.</Alert> : null}
      <Typography variant="h5" component="h2" sx={{ mb: 1.5 }}>Waiting for payment</Typography>
      <DataTable rows={data ?? []} loading={isLoading} error={error} onRetry={() => void refetch()} getRowKey={(p) => p.paymentId} exportFileName="pending-payments" emptyTitle="Nothing to confirm" emptyDescription="Unpaid invoices appear here." columns={[
        { id: 'org', label: 'Organization', exportValue: (p) => p.organizationName, render: (p) => p.organizationName }, { id: 'invoice', label: 'Invoice', exportValue: (p) => p.invoiceNumber, render: (p) => p.invoiceNumber },
        { id: 'plan', label: 'Plan', exportValue: (p) => `${p.planName} ${period(p)}`, render: (p) => `${p.planName}, ${period(p)}` }, { id: 'amount', label: 'Amount', align: 'right', exportValue: (p) => p.amount, render: (p) => formatMoney(p.amount, p.currency) },
        { id: 'online', label: 'Online payment', exportValue: (p) => p.onlineGateway, render: (p) => (p.onlineGateway ? `Opened with ${gatewayName(p.onlineGateway)}` : 'Not opened') },
        { id: 'date', label: 'Requested', exportValue: (p) => p.createdAt, render: (p) => formatDate(p.createdAt) }, { id: 'actions', label: 'Actions', align: 'right', render: (p) => <RowActions row={p} actions={[{ label: 'Confirm payment', onClick: setConfirming }]} /> },
      ]} />
      <Typography variant="h5" component="h2" sx={{ mt: 4, mb: 0.5 }}>Received</Typography>
      <Typography variant="body2" color="textSecondary" sx={{ mb: 1.5 }}>Refund in the Razorpay dashboard. The refund then shows here on its own. A full refund takes back the time it paid for, so the plan ends if no other payment covers it. A partial refund changes nothing. Printed codes keep working.</Typography>
      <DataTable rows={received.data ?? []} loading={received.isLoading} error={received.error} onRetry={() => void received.refetch()} getRowKey={(p) => p.paymentId} exportFileName="received-payments" emptyTitle="No payments yet" emptyDescription="Payments appear here when they arrive." columns={[
        { id: 'org', label: 'Organization', exportValue: (p) => p.organizationName, render: (p) => p.organizationName }, { id: 'invoice', label: 'Invoice', exportValue: (p) => p.invoiceNumber, render: (p) => p.invoiceNumber ?? '—' },
        { id: 'gateway', label: 'Paid with', exportValue: (p) => gatewayName(p.gateway), render: (p) => gatewayName(p.gateway) }, { id: 'reference', label: 'Reference', exportValue: (p) => p.reference, render: (p) => <Box sx={{ overflowWrap: 'anywhere' }}>{p.reference ?? '—'}</Box> },
        { id: 'amount', label: 'Amount', align: 'right', exportValue: (p) => p.amount, render: (p) => formatMoney(p.amount, p.currency) }, { id: 'refunded', label: 'Refunded', align: 'right', exportValue: (p) => p.refundedAmount, render: (p) => (p.refundedAmount > 0 ? formatMoney(p.refundedAmount, p.currency) : '—') },
        { id: 'status', label: 'Status', exportValue: (p) => (p.needsReview ? 'needs review' : p.status), render: (p) => (p.needsReview ? <><StatusChip status="open" label="Needs review" /><Typography variant="body2" color="textSecondary">{p.reviewReason ? REASONS[p.reviewReason] : ''}</Typography></> : <StatusChip status={p.status} label={p.status === 'succeeded' ? 'Received' : undefined} />) },
        { id: 'date', label: 'Received', exportValue: (p) => p.paidAt, render: (p) => formatDate(p.paidAt) }, { id: 'actions', label: 'Actions', align: 'right', render: (p) => <RowActions row={p} actions={[{ label: 'Close review', hidden: (x) => !x.needsReview, onClick: setClosing }]} /> },
      ]} />
      {closing ? <CloseReviewForm payment={closing} onClose={() => setClosing(null)} /> : null}
      {confirming ? <ConfirmForm payment={confirming} onClose={() => setConfirming(null)} /> : null}
    </>
  );
}

function ConfirmForm({ payment, onClose }: { payment: PendingPayment; onClose: () => void }) {
  const [reference, setReference] = useState('');
  const save = useSave({ save: () => api.post(`/platform/payments/${payment.paymentId}/confirm`, { reference }), refresh: ['platform', 'billing', 'dashboard'], success: 'Payment confirmed. The plan is active.', onDone: onClose });
  return (
    <FormDrawer open title="Confirm payment" submitLabel="Confirm payment" onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending}>
      <ErrorNotice error={save.error} />
      {payment.onlineGateway ? <Alert severity="info" sx={{ mb: 2 }}>The customer opened an online payment. If they paid there, it is confirmed on its own. Confirm here only money you received another way.</Alert> : null}
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}><Typography>{formatMoney(payment.amount, payment.currency)} from {payment.organizationName} for invoice {payment.invoiceNumber}.</Typography><TextField label="Bank or UPI reference" required value={reference} onChange={(e) => setReference(e.target.value)} slotProps={{ htmlInput: { maxLength: 200 } }} /></Box>
    </FormDrawer>
  );
}

function CloseReviewForm({ payment, onClose }: { payment: ReceivedPayment; onClose: () => void }) {
  const [note, setNote] = useState('');
  const save = useSave({ save: () => api.post(`/platform/payments/${payment.paymentId}/close-review`, { note }), refresh: ['platform', 'billing'], success: 'Review closed.', onDone: onClose });
  return (
    <FormDrawer open title="Close review" submitLabel="Close review" onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending}>
      <ErrorNotice error={save.error} />
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}>
        <Typography>{formatMoney(payment.amount, payment.currency)} from {payment.organizationName}, reference {payment.reference}. This sends no money back: a full refund in the dashboard closes the review on its own.</Typography>
        <TextField label="What did you do?" required multiline minRows={2} value={note} onChange={(e) => setNote(e.target.value)} helperText="The customer sees this in their audit log." slotProps={{ htmlInput: { maxLength: 500 } }} />
      </Box>
    </FormDrawer>
  );
}
