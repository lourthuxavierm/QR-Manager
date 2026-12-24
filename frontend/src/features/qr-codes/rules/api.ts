import { useQuery } from '@tanstack/react-query';
import { api } from '../../../core/api';

export type ConditionType = 'device' | 'operating_system' | 'country' | 'language' | 'weekday' | 'time';
/** `values` for a list, `from` (included) and `to` (excluded) as HH:mm for a time. */
export interface RuleCondition { type: ConditionType; values?: string[] | null; from?: string | null; to?: string | null }
export interface VisitorRule { id: number | null; name: string; url: string; enabled: boolean; conditions: RuleCondition[] }
export type ScheduleState = 'open' | 'not_started' | 'ended';
export interface CodeRules {
  timezone: string;
  /** False: existing rules keep working, and can only be removed or switched off. */
  planAllows: boolean;
  schedule: { startsAt: string; endsAt: string | null; fallbackUrl: string | null; state: ScheduleState } | null;
  password: { hint: string | null; updatedAt: string } | null;
  rules: VisitorRule[];
  /** False when the service gets no country from its network, so country conditions never match. */
  countryAvailable: boolean;
}
export interface TestVisitor { device: string; operatingSystem: string; country: string | null; language: string | null; at: string | null }
export interface TestResult { outcome: string; url: string | null; ruleName: string | null; schedule: ScheduleState; asksPassword: boolean }

export const rulesApi = {
  saveSchedule: (id: number, body: { enabled: boolean; startsAt?: string; endsAt?: string | null; fallbackUrl?: string | null }) => api.put<CodeRules>(`/qr-codes/${id}/schedule`, body),
  savePassword: (id: number, body: { enabled: boolean; password?: string | null; hint?: string | null }) => api.put<CodeRules>(`/qr-codes/${id}/password`, body),
  saveRules: (id: number, rules: VisitorRule[]) => api.put<CodeRules>(`/qr-codes/${id}/rules`, { rules }),
  test: (id: number, visitor: TestVisitor) => api.post<TestResult>(`/qr-codes/${id}/rules/test`, visitor),
};

export const useCodeRules = (id: number) => useQuery({ queryKey: ['qr-codes', id, 'rules'], queryFn: () => api.get<CodeRules>(`/qr-codes/${id}/rules`) });
