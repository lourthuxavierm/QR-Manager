import { useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';
import { usePermission } from '../../core/auth';

export interface Organization { id: number; name: string; slug: string; legalName: string | null; taxIdentifier: string | null; defaultCurrency: string; timezone: string; requireTwoStep: boolean }
export interface Branch { id: number; code: string; name: string; email: string | null; phone: string | null; addressLine1: string | null; city: string | null; state: string | null; postalCode: string | null; status: 'active' | 'inactive' | 'archived' }
export interface RoleAssignment { roleId: number; roleName: string; branchId: number | null; branchName: string | null }
export interface Member { userId: number; name: string; email: string; isOwner: boolean; status: 'active' | 'suspended'; joinedAt: string | null; lastLoginAt: string | null; roles: RoleAssignment[]; twoStepEnabled: boolean }
export interface Invitation { id: number; email: string; roleName: string; branchName: string | null; expiresAt: string; expired: boolean }
export interface Permission { code: string; name: string; description: string | null }
export interface Role { id: number; code: string; name: string; description: string | null; isSystem: boolean; permissions: string[]; memberCount: number }
export interface ReminderSettings { planReminders: boolean; invoiceReminders: boolean; scanLimitReminders: boolean; apiKeyReminders: boolean }
export type SaveBranch = Omit<Branch, 'id' | 'status'>;

export const organizationApi = {
  update: (body: Pick<Organization, 'name' | 'legalName' | 'taxIdentifier' | 'timezone'>) => api.put<Organization>('/organization', body),
  updateReminders: (body: ReminderSettings) => api.put<ReminderSettings>('/organization/reminders', body),
  saveBranch: (id: number | null, body: SaveBranch) => (id ? api.put<Branch>(`/branches/${id}`, body) : api.post<Branch>('/branches', body)),
  changeBranchStatus: (id: number, status: Branch['status']) => api.put<Branch>(`/branches/${id}/status`, { status }),
  invite: (body: { email: string; roleId: number; branchId: number | null }) => api.post('/members/invitations', body),
  revokeInvitation: (id: number) => api.delete(`/members/invitations/${id}`),
  setRoles: (userId: number, roles: { roleId: number; branchId: number | null }[]) => api.put(`/members/${userId}/roles`, { roles }),
  setMemberStatus: (userId: number, status: 'active' | 'suspended' | 'left') => api.put(`/members/${userId}/status`, { status }),
  transferOwnership: (userId: number) => api.post(`/members/${userId}/transfer-ownership`),
  resetTwoStep: (userId: number) => api.post(`/members/${userId}/reset-two-step`),
  requireTwoStep: (required: boolean) => api.put('/organization/two-step', { required }),
  saveRole: (id: number | null, body: { name: string; description: string | null; permissions: string[] }) => (id ? api.put<Role>(`/roles/${id}`, body) : api.post<Role>('/roles', body)),
  archiveRole: (id: number) => api.delete(`/roles/${id}`),
};

export const useOrganization = () => useQuery({ queryKey: ['organization'], queryFn: () => api.get<Organization>('/organization') });
export const useReminderSettings = () => useQuery({ queryKey: ['organization', 'reminders'], queryFn: () => api.get<ReminderSettings>('/organization/reminders') });
/** Empty for people who can't read branches, so pickers simply hide. */
export const useBranches = () => useQuery({ queryKey: ['branches'], queryFn: () => api.get<Branch[]>('/branches'), enabled: usePermission('branches.view') });
export const useMembers = () => useQuery({ queryKey: ['members'], queryFn: () => api.get<Member[]>('/members') });
export const useInvitations = () => useQuery({ queryKey: ['members', 'invitations'], queryFn: () => api.get<Invitation[]>('/members/invitations') });
export const useRoles = () => useQuery({ queryKey: ['roles'], queryFn: () => api.get<Role[]>('/roles') });
export const usePermissionList = () => useQuery({ queryKey: ['roles', 'permissions'], queryFn: () => api.get<Permission[]>('/roles/permissions') });
