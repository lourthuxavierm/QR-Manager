'use client';

import { Box, Typography } from '@mui/material';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { api } from '../../../core/api';
import type { PagedResult } from '../../../core/types';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { RowActions } from '../../../shared/components/RowActions/RowActions';
import { SearchBox } from '../../../shared/components/SearchBox/SearchBox';
import { useListState } from '../../../shared/hooks/useListState';
import { useSave } from '../../../shared/hooks/useSave';
import { formatDate, formatMoney } from '../../../shared/utils/format';
import { AssignPlanForm } from '../components/AssignPlanForm';
import type { Customer } from '../components/AssignPlanForm';

export function CustomersPage() {
  const list = useListState();
  const [assigning, setAssigning] = useState<Customer | null>(null);
  const query = { pageNumber: list.page + 1, pageSize: list.pageSize, search: list.query.search };
  const { data, isLoading, error, refetch } = useQuery({ queryKey: ['platform', 'customers', query], queryFn: () => api.get<PagedResult<Customer>>('/platform/customers', query), placeholderData: keepPreviousData });
  const voidInvoice = useSave({ save: (c: Customer) => api.post(`/platform/customers/${c.id}/invoices/${c.unpaidInvoice!.id}/void`), refresh: ['platform', 'billing'] });
  return (
    <>
      <PageHeader title="Customers" description="Assign a plan at an agreed price until an agreed day. The customer gets an invoice, and the plan starts when it is paid." />
      <Box sx={{ mb: 2 }}><SearchBox label="Search by name or owner email" value={list.search} onChange={list.setSearch} /></Box>
      <DataTable
        rows={data?.items ?? []} loading={isLoading} error={error} onRetry={() => void refetch()} getRowKey={(c) => c.id} exportFileName="customers"
        totalCount={data?.totalCount} page={list.page} pageSize={list.pageSize} onPageChange={list.handlePageChange} onPageSizeChange={list.handlePageSizeChange}
        emptyTitle={list.search ? 'No matching customers' : 'No customers yet'} emptyDescription={list.search ? 'Try another name or email.' : 'Organizations appear here after they sign up.'}
        columns={[
          { id: 'name', label: 'Organization', exportValue: (c) => c.name, render: (c) => <Box sx={{ overflowWrap: 'anywhere' }}><Typography variant="body2" sx={{ fontWeight: 600 }}>{c.name}</Typography><Typography variant="body2" color="textSecondary">{c.ownerEmail ?? 'No owner'}</Typography></Box> },
          { id: 'plan', label: 'Plan', exportValue: (c) => c.planName, render: (c) => c.planName },
          { id: 'until', label: 'Paid until', exportValue: (c) => c.paidUntil, render: (c) => <>{formatDate(c.paidUntil)}{c.cancelsAtPeriodEnd ? <Typography variant="body2" color="textSecondary">Won’t renew</Typography> : null}</> },
          { id: 'unpaid', label: 'Unpaid invoice', exportValue: (c) => c.unpaidInvoice?.number, render: (c) => (c.unpaidInvoice ? `${c.unpaidInvoice.number}, ${formatMoney(c.unpaidInvoice.total, c.unpaidInvoice.currency)}` : '—') },
          { id: 'created', label: 'Signed up', exportValue: (c) => c.createdAt, render: (c) => formatDate(c.createdAt) },
          { id: 'actions', label: 'Actions', align: 'right', render: (c) => <RowActions row={c} actions={[
            { label: 'Assign plan', hidden: (x) => !!x.unpaidInvoice, onClick: setAssigning },
            { label: 'Cancel invoice', color: 'error', hidden: (x) => !x.unpaidInvoice, onClick: (x) => voidInvoice.mutateAsync(x), successMessage: 'Invoice cancelled.', confirm: { title: 'Cancel this invoice?', message: (x) => `${x.name} can no longer pay invoice ${x.unpaidInvoice?.number}. We tell them by email. Do this only if no payment is on its way.`, confirmLabel: 'Cancel invoice' } },
          ]} /> },
        ]}
      />
      {assigning ? <AssignPlanForm customer={assigning} onClose={() => setAssigning(null)} /> : null}
    </>
  );
}
