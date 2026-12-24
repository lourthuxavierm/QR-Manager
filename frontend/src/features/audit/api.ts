import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';
import type { PagedResult } from '../../core/types';
import { humanize } from '../../shared/utils/format';

export type ActorType = 'user' | 'api_key' | 'staff' | 'system';
export interface AuditLogEntry {
  id: number;
  action: string;
  entityType: string;
  entityId: number | null;
  actorName: string | null;
  oldValues: string | null;
  newValues: string | null;
  occurredAt: string;
  /** Null on entries from before the type was recorded. */
  actorType: ActorType | null;
  ipAddress: string | null;
  userAgent: string | null;
  requestId: string | null;
}
export interface AuditOptions { advanced: boolean; security: boolean; exportLimit: number; people: { id: number; name: string }[] }
export interface AuditFilter { group?: string; entityType?: string; entityId?: number; from?: string; to?: string; personId?: number }
export interface SecurityEvent { id: number; event: string; severity: 'info' | 'low' | 'medium' | 'high' | 'critical'; personName: string | null; apiKeyName: string | null; reason: string | null; ipAddress: string | null; userAgent: string | null; occurredAt: string }

const LABELS: Record<string, string> = {
  'qr.created': 'QR code created', 'qr.updated': 'QR code details changed', 'qr.design_changed': 'QR design changed', 'qr.destination_changed': 'Destination changed',
  'qr.rules_changed': 'Visitor rules changed', 'qr.schedule_changed': 'QR code schedule changed', 'qr.password_changed': 'QR code password changed',
  'qr.status_changed': 'QR status changed', 'qr.blocked_by_platform': 'QR code blocked after a safety review', 'bulk.completed': 'Bulk generation finished',
  'campaign.codes_added': 'QR codes added to a campaign', 'campaign.code_removed': 'QR code removed from a campaign', 'member.roles_changed': 'Member’s roles changed',
  'account.two_step_on': 'Two-step verification turned on',
  'account.two_step_off': 'Two-step verification turned off',
  'account.two_step_moved': 'Authenticator app changed',
  'account.recovery_codes_replaced': 'Recovery codes replaced',
  'account.recovery_code_used': 'Signed in with a recovery code',
  'member.two_step_reset': 'Member’s two-step verification reset',
  'organization.two_step_requirement_changed': 'Two-step requirement changed',
  'member.status_changed': 'Member’s status changed',
  'member.invitation_revoked': 'Invitation cancelled',
  'api_key.created': 'API key created',
  'api_key.revoked': 'API key revoked',
  'organization.reminders_changed': 'Reminder emails changed',
  'billing.invoice_issued': 'Invoice issued',
  'billing.invoice_voided': 'Invoice cancelled',
  'billing.payment_confirmed': 'Payment confirmed',
  'billing.payment_started': 'Online payment opened',
  'billing.payment_failed': 'Online payment failed',
  'billing.payment_needs_review': 'Payment needs a review',
  'billing.payment_review_closed': 'Payment review closed',
  'billing.payment_refunded': 'Payment refunded',
  'billing.plan_shortened_by_refund': 'Plan shortened after a refund',
  'billing.subscription_cancelled': 'Subscription cancelled',
  'domain.added': 'Domain added',
  'domain.verified': 'Domain verified',
  'domain.check_failed': 'Domain check failed',
  'domain.recovered': 'Domain passed its check again',
  'domain.released': 'Domain moved to another organization',
  'domain.default_changed': 'Domain for new codes changed',
  'domain.retired': 'Domain retired',
  'domain.brought_back': 'Domain brought back',
  'domain.removed': 'Domain removed',
  'branding.updated': 'Branding changed',
  'branding.removed': 'Branding removed',
  'webhook.secret_rotated': 'Webhook secret replaced',
  'webhook.turned_off': 'Webhook turned off after failures',
  'audit.exported': 'Audit log exported',
};

export const describeAction = (action: string) => LABELS[action] ?? humanize(action);

export function describeActor(entry: Pick<AuditLogEntry, 'actorName' | 'actorType'>): string {
  if (entry.actorType === 'staff') return 'QR Manager support';
  if (entry.actorType === 'api_key') return entry.actorName ? `API key ${entry.actorName}` : 'API key';
  if (entry.actorType === 'system') return 'System';
  return entry.actorName ?? 'System or API key';
}

const SECURITY: Record<string, string> = {
  'sign_in.succeeded': 'Signed in', 'sign_in.failed': 'Wrong password or code', 'sign_in.locked': 'Account locked after wrong passwords', 'password.changed': 'Password changed', 'password.reset': 'Password reset by email',
  'session.revoked': 'Signed out everywhere: an old session was used again', 'api_key.refused': 'API key refused',
};
const REASONS: Record<string, string> = { wrong_secret: 'wrong secret', revoked: 'the key is revoked', expired: 'the key has expired', plan: 'API access is not in your plan' };

export const describeSecurityEvent = (e: Pick<SecurityEvent, 'event' | 'reason'>) => `${SECURITY[e.event] ?? humanize(e.event)}${e.reason ? `: ${REASONS[e.reason] ?? humanize(e.reason)}` : ''}`;

export const exportAuditLogs = (filter: AuditFilter) => api.download('/audit-logs/export', filter);
export const useAuditOptions = () => useQuery({ queryKey: ['audit-logs', 'options'], queryFn: () => api.get<AuditOptions>('/audit-logs/options') });
export const useAuditLogs = (query: AuditFilter & { pageNumber: number; pageSize: number }) =>
  useQuery({ queryKey: ['audit-logs', query], queryFn: () => api.get<PagedResult<AuditLogEntry>>('/audit-logs', query), placeholderData: keepPreviousData });
export const useSecurityEvents = (query: { pageNumber: number; pageSize: number }) =>
  useQuery({ queryKey: ['audit-logs', 'security', query], queryFn: () => api.get<PagedResult<SecurityEvent>>('/audit-logs/security', query), placeholderData: keepPreviousData });
