import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';
import type { PagedResult } from '../../core/types';
import { humanize } from '../../shared/utils/format';

export interface AuditLogEntry {
  id: number;
  action: string;
  entityType: string;
  entityId: number | null;
  actorName: string | null;
  oldValues: string | null;
  newValues: string | null;
  occurredAt: string;
}

const LABELS: Record<string, string> = {
  'qr.created': 'QR code created', 'qr.updated': 'QR code details changed', 'qr.design_changed': 'QR design changed', 'qr.destination_changed': 'Destination changed',
  'qr.status_changed': 'QR status changed', 'qr.blocked_by_platform': 'QR code blocked after a safety review', 'bulk.completed': 'Bulk generation finished',
  'campaign.codes_added': 'QR codes added to a campaign', 'campaign.code_removed': 'QR code removed from a campaign', 'member.roles_changed': 'Member’s roles changed',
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
};

export const describeAction = (action: string) => LABELS[action] ?? humanize(action);

export const useAuditLogs = (query: { pageNumber: number; pageSize: number; entityType?: string }) =>
  useQuery({ queryKey: ['audit-logs', query], queryFn: () => api.get<PagedResult<AuditLogEntry>>('/audit-logs', query), placeholderData: keepPreviousData });
