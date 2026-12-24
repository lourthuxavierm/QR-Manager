'use client';

import { Box, Button, TextField } from '@mui/material';
import { useState } from 'react';
import { usePermission } from '../../../core/auth';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { RowActions } from '../../../shared/components/RowActions/RowActions';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import { useSave } from '../../../shared/hooks/useSave';
import { organizationApi, useBranches } from '../api';
import type { Branch } from '../api';

export function BranchesPage() {
  const canManage = usePermission('branches.manage');
  const [editing, setEditing] = useState<Branch | 'new' | null>(null);
  const { data, isLoading, error, refetch } = useBranches();
  const status = useSave({ save: ({ id, next }: { id: number; next: Branch['status'] }) => organizationApi.changeBranchStatus(id, next), refresh: ['branches'] });
  return (
    <>
      <PageHeader title="Branches" description="Assign QR codes, campaigns and staff to a branch." actions={canManage ? <Button variant="contained" onClick={() => setEditing('new')}>New branch</Button> : null} />
      <DataTable rows={data ?? []} loading={isLoading} error={error} onRetry={() => void refetch()} getRowKey={(b) => b.id} exportFileName="branches" emptyTitle="No branches yet" emptyDescription="Add one for each shop or office." columns={[
        { id: 'name', label: 'Name', sortable: true, sortValue: (b) => b.name, render: (b) => <Box sx={{ fontWeight: 600 }}>{b.name}</Box> },
        { id: 'code', label: 'Code', sortable: true, sortValue: (b) => b.code, render: (b) => b.code },
        { id: 'place', label: 'Place', sortValue: (b) => [b.city, b.state].filter(Boolean).join(', '), render: (b) => [b.city, b.state].filter(Boolean).join(', ') || '—' },
        { id: 'phone', label: 'Phone', sortValue: (b) => b.phone, render: (b) => b.phone ?? '—' },
        { id: 'status', label: 'Status', sortValue: (b) => b.status, render: (b) => <StatusChip status={b.status} /> },
        ...(canManage ? [{ id: 'actions', label: 'Actions', align: 'right' as const, render: (b: Branch) => <RowActions row={b} actions={[
          { label: 'Edit', onClick: setEditing },
          { label: 'Deactivate', color: 'warning', hidden: (x) => x.status !== 'active', onClick: (x) => status.mutateAsync({ id: x.id, next: 'inactive' }), successMessage: 'Branch deactivated.', confirm: { title: 'Deactivate this branch?', message: 'Its QR codes keep working. You can’t assign new ones to it.' } },
          { label: 'Activate', hidden: (x) => x.status !== 'inactive', onClick: (x) => status.mutateAsync({ id: x.id, next: 'active' }), successMessage: 'Branch activated.' },
        ]} /> }] : []),
      ]} />
      {editing ? <BranchForm branch={editing === 'new' ? null : editing} onClose={() => setEditing(null)} /> : null}
    </>
  );
}

function BranchForm({ branch, onClose }: { branch: Branch | null; onClose: () => void }) {
  const [form, setForm] = useState({ code: branch?.code ?? '', name: branch?.name ?? '', email: branch?.email ?? '', phone: branch?.phone ?? '', addressLine1: branch?.addressLine1 ?? '', city: branch?.city ?? '', state: branch?.state ?? '', postalCode: branch?.postalCode ?? '' });
  const save = useSave({ save: () => organizationApi.saveBranch(branch?.id ?? null, form), refresh: ['branches', 'qr-codes', 'campaigns'], success: 'Branch saved.', onDone: onClose });
  const field = (key: keyof typeof form, maxLength: number) => ({ value: form[key], onChange: (e: { target: { value: string } }) => setForm({ ...form, [key]: e.target.value }), slotProps: { htmlInput: { maxLength } } });
  return (
    <FormDrawer open title={branch ? 'Edit branch' : 'New branch'} onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending}>
      <ErrorNotice error={save.error} />
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}>
        <TextField label="Name" required {...field('name', 200)} />
        <TextField label="Code" required disabled={!!branch} helperText={branch ? 'The code can’t change' : 'Short and unique, e.g. BLR01'} {...field('code', 50)} />
        <TextField label="Phone" {...field('phone', 30)} />
        <TextField label="Email" type="email" {...field('email', 254)} />
        <TextField label="Address" {...field('addressLine1', 250)} />
        <TextField label="City" {...field('city', 100)} />
        <Box sx={{ display: 'grid', gridTemplateColumns: '2fr 1fr', gap: 2 }}><TextField label="State" {...field('state', 100)} /><TextField label="PIN code" {...field('postalCode', 20)} /></Box>
      </Box>
    </FormDrawer>
  );
}
