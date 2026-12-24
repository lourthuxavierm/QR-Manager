import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';
import type { PagedResult } from '../../core/types';

export interface ApiKey { id: number; name: string; prefix: string; scopes: string[]; createdAt: string; expiresAt: string | null; lastUsedAt: string | null; revokedAt: string | null }
/** success: below 400, rejected: 400 to 499, failed: 500 and above. */
export type ApiCallResult = 'success' | 'rejected' | 'failed';
export interface ApiCall { id: number; occurredAt: string; apiKeyId: number; keyName: string; method: string; endpoint: string; status: number; durationMs: number; requestId: string | null }
export interface ApiUsageEndpoint { method: string; endpoint: string; requests: number; rejected: number; failed: number; averageMs: number }
export interface ApiUsageSummary {
  from: string;
  to: string;
  requests: number;
  errors: number;
  averageMs: number;
  daily: { date: string; requests: number; errors: number }[];
  keys: { apiKeyId: number; keyName: string; requests: number; errors: number }[];
  endpoints: ApiUsageEndpoint[];
}
export interface UsageQuery { from?: string; to?: string; apiKeyId?: number }

export const useApiKeys = () => useQuery({ queryKey: ['api-keys'], queryFn: () => api.get<ApiKey[]>('/api-keys') });
export const useUsageSummary = (query: UsageQuery) =>
  useQuery({ queryKey: ['api-keys', 'usage-summary', query], queryFn: () => api.get<ApiUsageSummary>('/api-keys/usage/summary', query), placeholderData: keepPreviousData });
export const useApiCalls = (query: UsageQuery & { result?: ApiCallResult; pageNumber: number; pageSize: number }) =>
  useQuery({ queryKey: ['api-keys', 'usage', query], queryFn: () => api.get<PagedResult<ApiCall>>('/api-keys/usage', query), placeholderData: keepPreviousData });

export function statusLabel(status: number): string {
  if (status < 400) return `${status} Success`;
  const names: Record<number, string> = { 400: 'Invalid', 401: 'Key refused', 403: 'Not allowed', 404: 'Not found', 409: 'Conflict', 429: 'Too many requests', 499: 'Cancelled by caller' };
  return `${status} ${names[status] ?? (status < 500 ? 'Rejected' : 'Failed')}`;
}

/** Below one in a hundred but not zero is "under 1%", so an error is never rounded away. */
export function errorRate(errors: number, requests: number): string {
  if (!requests || !errors) return '0%';
  const percent = (errors / requests) * 100;
  return percent < 1 ? 'under 1%' : `${Math.round(percent)}%`;
}
