'use client';

import { Box, Button, Checkbox, FormControlLabel, FormGroup, TextField, Typography } from '@mui/material';
import { useState } from 'react';
import { usePermission } from '../../../core/auth';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { RowActions } from '../../../shared/components/RowActions/RowActions';
import { useSave } from '../../../shared/hooks/useSave';
import { organizationApi, usePermissionList, useRoles } from '../api';
import type { Role } from '../api';

const GROUPS: [string, string[]][] = [['QR codes', ['qr', 'template', 'bulk']], ['Marketing', ['campaign', 'analytics']], ['Organization', ['organization', 'branches', 'users', 'roles', 'audit']], ['Account', ['billing', 'api']]];

export function RolesPage() {
  const canManage = usePermission('roles.manage');
  const [editing, setEditing] = useState<Role | 'new' | null>(null);
  const { data, isLoading, error, refetch } = useRoles();
  const archive = useSave({ save: (id: number) => organizationApi.archiveRole(id), refresh: ['roles'] });
  return (
    <>
      <PageHeader title="Roles" description="Super Admin has every permission. Create roles for everyone else." actions={canManage ? <Button variant="contained" onClick={() => setEditing('new')}>New role</Button> : null} />
      <DataTable rows={data ?? []} loading={isLoading} error={error} onRetry={() => void refetch()} getRowKey={(r) => r.id} exportFileName="roles" columns={[
        { id: 'name', label: 'Role', sortValue: (r) => r.name, render: (r) => <><Typography variant="body2" sx={{ fontWeight: 600 }}>{r.name}</Typography><Typography variant="body2" color="textSecondary">{r.description}</Typography></> },
        { id: 'permissions', label: 'Permissions', align: 'right', sortValue: (r) => r.permissions.length, render: (r) => (r.isSystem ? 'All' : r.permissions.length) },
        { id: 'members', label: 'Members', align: 'right', sortValue: (r) => r.memberCount, render: (r) => r.memberCount },
        ...(canManage ? [{ id: 'actions', label: 'Actions', align: 'right' as const, render: (r: Role) => r.isSystem ? null : <RowActions row={r} actions={[
          { label: 'Edit', onClick: setEditing },
          { label: 'Archive', color: 'error', onClick: (x) => archive.mutateAsync(x.id), successMessage: 'Role archived.', confirm: { title: 'Archive this role?', message: 'You can’t assign it any more.' } },
        ]} /> }] : []),
      ]} />
      {editing ? <RoleForm role={editing === 'new' ? null : editing} onClose={() => setEditing(null)} /> : null}
    </>
  );
}

function RoleForm({ role, onClose }: { role: Role | null; onClose: () => void }) {
  const { data: all } = usePermissionList();
  const [name, setName] = useState(role?.name ?? '');
  const [description, setDescription] = useState(role?.description ?? '');
  const [chosen, setChosen] = useState(new Set(role?.permissions ?? []));
  const save = useSave({ save: () => organizationApi.saveRole(role?.id ?? null, { name, description: description || null, permissions: [...chosen] }), refresh: ['roles', 'members'], success: 'Role saved.', onDone: onClose });
  const toggle = (code: string) => { const next = new Set(chosen); if (!next.delete(code)) next.add(code); setChosen(next); };
  return (
    <FormDrawer open title={role ? 'Edit role' : 'New role'} onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending} submitDisabled={chosen.size === 0}>
      <ErrorNotice error={save.error} />
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}>
        <TextField label="Name" required value={name} onChange={(e) => setName(e.target.value)} placeholder="Branch manager" slotProps={{ htmlInput: { maxLength: 120 } }} />
        <TextField label="Description" value={description} onChange={(e) => setDescription(e.target.value)} slotProps={{ htmlInput: { maxLength: 500 } }} />
        {GROUPS.map(([label, prefixes]) => (
          <FormGroup key={label} role="group" aria-label={label}>
            <Typography variant="h6" component="h3">{label}</Typography>
            {(all ?? []).filter((p) => prefixes.includes(p.code.split('.')[0])).map((p) => <FormControlLabel key={p.code} control={<Checkbox size="small" checked={chosen.has(p.code)} onChange={() => toggle(p.code)} />} label={p.name} />)}
          </FormGroup>
        ))}
      </Box>
    </FormDrawer>
  );
}
