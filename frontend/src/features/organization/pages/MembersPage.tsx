'use client';

import { Box, Button, Chip, IconButton, MenuItem, TextField, Typography } from '@mui/material';
import CloseIcon from '@mui/icons-material/Close';
import { useState } from 'react';
import { useAuthStore, usePermission } from '../../../core/auth';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { RowActions } from '../../../shared/components/RowActions/RowActions';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import { useSave } from '../../../shared/hooks/useSave';
import { formatDate, formatDateTime } from '../../../shared/utils/format';
import { BranchSelect } from '../../qr-codes/components/AssignmentFields';
import { organizationApi, useInvitations, useMembers, useRoles } from '../api';
import type { Member } from '../api';

export function MembersPage() {
  const me = useAuthStore((s) => s.user);
  const canManage = usePermission('users.manage');
  const [open, setOpen] = useState<Member | 'invite' | null>(null);
  const members = useMembers();
  const invitations = useInvitations();
  const status = useSave({ save: ({ id, next }: { id: number; next: 'active' | 'suspended' | 'left' }) => organizationApi.setMemberStatus(id, next), refresh: ['members', 'roles'] });
  const transfer = useSave({ save: (id: number) => organizationApi.transferOwnership(id), refresh: ['members'], onDone: () => window.location.reload() });
  const reset = useSave({ save: (id: number) => organizationApi.resetTwoStep(id), refresh: ['members'] });
  const revoke = useSave({ save: (id: number) => organizationApi.revokeInvitation(id), refresh: ['members'] });

  return (
    <>
      <PageHeader title="Members" actions={canManage ? <Button variant="contained" onClick={() => setOpen('invite')}>Invite member</Button> : null} />
      <DataTable rows={members.data ?? []} loading={members.isLoading} error={members.error} onRetry={() => void members.refetch()} getRowKey={(m) => m.userId} exportFileName="members" columns={[
        { id: 'name', label: 'Name', sortable: true, sortValue: (m) => m.name, render: (m) => <><Typography variant="body2" sx={{ fontWeight: 600 }}>{m.name}{m.userId === me?.id ? ' (you)' : ''}</Typography><Typography variant="body2" color="textSecondary">{m.email}</Typography></> },
        { id: 'roles', label: 'Roles', exportValue: (m) => m.roles.map((r) => r.roleName).join('; '), render: (m) => <Box sx={{ display: 'flex', gap: 0.5, flexWrap: 'wrap' }}>{m.isOwner ? <Chip size="small" color="primary" label="Owner" /> : m.roles.map((r) => <Chip key={`${r.roleId}-${r.branchId}`} size="small" label={r.branchName ? `${r.roleName}, ${r.branchName}` : r.roleName} />)}</Box> },
        { id: 'status', label: 'Status', sortValue: (m) => m.status, render: (m) => <StatusChip status={m.status} /> },
        { id: 'two-step', label: 'Two-step', sortValue: (m) => (m.twoStepEnabled ? 1 : 0), exportValue: (m) => (m.twoStepEnabled ? 'On' : 'Off'), render: (m) => (m.twoStepEnabled ? 'On' : 'Off') },
        { id: 'login', label: 'Last sign-in', sortValue: (m) => m.lastLoginAt, render: (m) => formatDateTime(m.lastLoginAt) },
        ...(canManage || me?.isOwner ? [{ id: 'actions', label: 'Actions', align: 'right' as const, render: (m: Member) => m.isOwner || m.userId === me?.id ? null : <RowActions row={m} actions={[
          { label: 'Roles', permission: 'users.manage', onClick: setOpen },
          { label: 'Suspend', permission: 'users.manage', color: 'warning', hidden: (x) => x.status !== 'active', onClick: (x) => status.mutateAsync({ id: x.userId, next: 'suspended' }), successMessage: 'Member suspended.', confirm: { title: 'Suspend this member?', message: 'They lose access at once. You can activate them again.' } },
          { label: 'Activate', permission: 'users.manage', hidden: (x) => x.status !== 'suspended', onClick: (x) => status.mutateAsync({ id: x.userId, next: 'active' }), successMessage: 'Member activated.' },
          { label: 'Reset two-step', permission: 'users.manage', color: 'warning', hidden: (x) => !x.twoStepEnabled, onClick: (x) => reset.mutateAsync(x.userId), successMessage: 'Two-step verification was reset.', confirm: { title: 'Reset two-step verification?', message: (x) => `Only do this if you are sure that ${x.name} lost their phone and recovery codes: speak to them first. They are signed out everywhere and can sign in without a code until they set it up again. We will email them.`, confirmLabel: 'Reset' } },
          { label: 'Make owner', hidden: (x) => !me?.isOwner || x.status !== 'active', onClick: (x) => transfer.mutateAsync(x.userId), confirm: { title: 'Transfer ownership?', message: (x) => `${x.name} becomes the owner. You keep your roles, but only ${x.name} can transfer ownership back.`, confirmLabel: 'Transfer' } },
          { label: 'Remove', permission: 'users.manage', color: 'error', onClick: (x) => status.mutateAsync({ id: x.userId, next: 'left' }), successMessage: 'Member removed.', confirm: { title: 'Remove this member?', message: (x) => `${x.name} loses access. The QR codes they made stay.` } },
        ]} /> }] : []),
      ]} />
      {invitations.data?.length ? <>
        <Typography variant="h5" component="h2" sx={{ mt: 4, mb: 1.5 }}>Open invitations</Typography>
        <DataTable rows={invitations.data} getRowKey={(i) => i.id} exportable={false} columns={[
          { id: 'email', label: 'Email', render: (i) => i.email }, { id: 'role', label: 'Role', render: (i) => (i.branchName ? `${i.roleName}, ${i.branchName}` : i.roleName) },
          { id: 'expires', label: 'Expires', render: (i) => (i.expired ? <StatusChip status="expired" /> : formatDate(i.expiresAt)) },
          { id: 'actions', label: 'Actions', align: 'right', render: (i) => <RowActions row={i} actions={[{ label: 'Cancel invitation', permission: 'users.manage', color: 'error', onClick: (x) => revoke.mutateAsync(x.id), successMessage: 'Invitation cancelled.' }]} /> },
        ]} />
      </> : null}
      {open === 'invite' ? <InviteForm onClose={() => setOpen(null)} /> : open ? <RolesForm member={open} onClose={() => setOpen(null)} /> : null}
    </>
  );
}

function RoleSelect({ value, onChange }: { value: number | null; onChange: (id: number) => void }) {
  const { data } = useRoles();
  return <TextField select required fullWidth label="Role" value={value ?? ''} onChange={(e) => onChange(Number(e.target.value))}>{(data ?? []).map((r) => <MenuItem key={r.id} value={r.id}>{r.name}</MenuItem>)}</TextField>;
}

function InviteForm({ onClose }: { onClose: () => void }) {
  const [email, setEmail] = useState('');
  const [roleId, setRoleId] = useState<number | null>(null);
  const [branchId, setBranchId] = useState<number | null>(null);
  const save = useSave({ save: () => organizationApi.invite({ email, roleId: roleId!, branchId }), refresh: ['members'], success: 'Invitation sent.', onDone: onClose });
  return (
    <FormDrawer open title="Invite member" submitLabel="Send invitation" onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending} submitDisabled={!roleId}>
      <ErrorNotice error={save.error} />
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}>
        <TextField type="email" label="Email" required value={email} onChange={(e) => setEmail(e.target.value)} />
        <RoleSelect value={roleId} onChange={setRoleId} />
        <BranchSelect label="Access to" value={branchId} onChange={setBranchId} />
        <Typography variant="body2" color="textSecondary">Need a different set of permissions? Create a role first.</Typography>
      </Box>
    </FormDrawer>
  );
}

function RolesForm({ member, onClose }: { member: Member; onClose: () => void }) {
  const [rows, setRows] = useState<{ roleId: number | null; branchId: number | null }[]>(member.roles.length ? member.roles.map(({ roleId, branchId }) => ({ roleId, branchId })) : [{ roleId: null, branchId: null }]);
  const save = useSave({ save: () => organizationApi.setRoles(member.userId, rows.map((r) => ({ roleId: r.roleId!, branchId: r.branchId }))), refresh: ['members', 'roles'], success: 'Roles updated.', onDone: onClose });
  const set = (index: number, change: Partial<(typeof rows)[number]>) => setRows(rows.map((r, i) => (i === index ? { ...r, ...change } : r)));
  return (
    <FormDrawer open title={`Roles of ${member.name}`} onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending} submitDisabled={rows.some((r) => !r.roleId)}>
      <ErrorNotice error={save.error} />
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}>
        {rows.map((row, i) => (
          <Box key={i} sx={{ display: 'grid', gridTemplateColumns: 'minmax(0, 1fr) auto', gap: 1, alignItems: 'start' }}>
            <Box sx={{ display: 'grid', gap: 1.5 }}><RoleSelect value={row.roleId} onChange={(roleId) => set(i, { roleId })} /><BranchSelect label="Access to" value={row.branchId} onChange={(branchId) => set(i, { branchId })} /></Box>
            <IconButton aria-label="Remove role" disabled={rows.length === 1} onClick={() => setRows(rows.filter((_, x) => x !== i))}><CloseIcon fontSize="small" /></IconButton>
          </Box>
        ))}
        <Button sx={{ justifySelf: 'start' }} onClick={() => setRows([...rows, { roleId: null, branchId: null }])}>Add another role</Button>
      </Box>
    </FormDrawer>
  );
}
