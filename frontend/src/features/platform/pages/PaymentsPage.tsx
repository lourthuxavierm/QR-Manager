'use client';

import { Box, TextField, Typography } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { api } from '../../../core/api';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { RowActions } from '../../../shared/components/RowActions/RowActions';
import { useSave } from '../../../shared/hooks/useSave';
import { formatDate, formatMoney } from '../../../shared/utils/format';

interface PendingPayment { paymentId: number; organizationId: number; organizationName: string; invoiceNumber: string; planName: string; billingCycle: string; amount: number; currency: string; createdAt: string }

export function PaymentsPage() {
  const [confirming, setConfirming] = useState<PendingPayment | null>(null);
  const { data, isLoading, error, refetch } = useQuery({ queryKey: ['platform', 'payments'], queryFn: () => api.get<PendingPayment[]>('/platform/payments') });
  return (
    <>
      <PageHeader title="Payments" description="Confirm a payment after the money has arrived. The customer’s plan starts at once." />
      <DataTable rows={data ?? []} loading={isLoading} error={error} onRetry={() => void refetch()} getRowKey={(p) => p.paymentId} exportFileName="pending-payments" emptyTitle="Nothing to confirm" emptyDescription="Unpaid invoices appear here." columns={[
        { id: 'org', label: 'Organization', exportValue: (p) => p.organizationName, render: (p) => p.organizationName }, { id: 'invoice', label: 'Invoice', exportValue: (p) => p.invoiceNumber, render: (p) => p.invoiceNumber },
        { id: 'plan', label: 'Plan', exportValue: (p) => `${p.planName} ${p.billingCycle}`, render: (p) => `${p.planName}, ${p.billingCycle}` }, { id: 'amount', label: 'Amount', align: 'right', exportValue: (p) => p.amount, render: (p) => formatMoney(p.amount, p.currency) },
        { id: 'date', label: 'Requested', exportValue: (p) => p.createdAt, render: (p) => formatDate(p.createdAt) }, { id: 'actions', label: 'Actions', align: 'right', render: (p) => <RowActions row={p} actions={[{ label: 'Confirm payment', onClick: setConfirming }]} /> },
      ]} />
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
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}><Typography>{formatMoney(payment.amount, payment.currency)} from {payment.organizationName} for invoice {payment.invoiceNumber}.</Typography><TextField label="Bank or UPI reference" required value={reference} onChange={(e) => setReference(e.target.value)} slotProps={{ htmlInput: { maxLength: 200 } }} /></Box>
    </FormDrawer>
  );
}
