import { useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';

export type BillingCycle = 'monthly' | 'yearly';
export interface Entitlement { feature: string; enabled: boolean; limit: number | null }
export interface Plan { code: string; name: string; description: string | null; monthlyPrice: number; annualPrice: number; currency: string; selfService: boolean; entitlements: Entitlement[] }
export interface Subscription { planCode: string; planName: string; status: string; billingCycle: BillingCycle | null; currentPeriodEnd: string | null; cancelsAtPeriodEnd: boolean; accessEndsAt: string | null; dynamicCodesUsed: number; entitlements: Entitlement[] }
export interface Invoice { id: number; number: string; date: string; dueDate: string | null; description: string; subtotal: number; taxAmount: number; total: number; currency: string; status: string; paymentInstructions: string | null }

export const billingApi = {
  checkout: (planCode: string, billingCycle: BillingCycle) => api.post<Invoice>('/billing/checkout', { planCode, billingCycle }),
  voidInvoice: (id: number) => api.post(`/billing/invoices/${id}/void`),
  cancel: () => api.post('/billing/subscription/cancel'),
};
export const usePlans = () => useQuery({ queryKey: ['billing', 'plans'], queryFn: () => api.get<Plan[]>('/billing/plans') });
export const useSubscription = (enabled = true) => useQuery({ queryKey: ['billing', 'subscription'], queryFn: () => api.get<Subscription>('/billing/subscription'), enabled });
export const useInvoices = () => useQuery({ queryKey: ['billing', 'invoices'], queryFn: () => api.get<Invoice[]>('/billing/invoices') });
