import { useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';

export interface TwoStepStatus { enabled: boolean; recoveryCodesLeft: number; hasPassword: boolean; requiredBy: string | null }
export interface TwoStepSetup { key: string; uri: string; expiresAt: string }
export interface RecoveryCodes { recoveryCodes: string[] }
export interface LinkedLogin { provider: string; email: string | null; linkedAt: string }
export interface Proof { password: string; code: string }

export const accountApi = {
  setUpTwoStep: ({ password, code }: Proof) => api.post<TwoStepSetup>('/auth/two-step/setup', { password, code: code || null }),
  confirmTwoStep: (code: string) => api.post<RecoveryCodes>('/auth/two-step/confirm', { code }),
  newRecoveryCodes: (proof: Proof) => api.post<RecoveryCodes>('/auth/two-step/recovery-codes', proof),
  turnOffTwoStep: (proof: Proof) => api.post('/auth/two-step/turn-off', proof),
  linkGoogle: ({ password }: Proof) => api.post<{ url: string }>('/auth/google/link/start', { password }),
  finishGoogleLink: () => api.post('/auth/google/link/complete'),
  unlinkGoogle: ({ password }: Proof) => api.post('/auth/google/unlink', { password }),
};

export const useTwoStep = () => useQuery({ queryKey: ['two-step'], queryFn: () => api.get<TwoStepStatus>('/auth/two-step') });
export const useLinkedLogins = () => useQuery({ queryKey: ['linked-logins'], queryFn: () => api.get<LinkedLogin[]>('/auth/google/link') });

export const cardSx = { p: { xs: 2, md: 3 }, borderRadius: 2, maxWidth: 560, display: 'grid', gap: 2, mb: 3 };
