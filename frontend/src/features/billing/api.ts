import { useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';
import type { RazorpayAnswer } from './razorpay';

export type BillingCycle = 'monthly' | 'yearly';
export interface Entitlement { feature: string; enabled: boolean; limit: number | null }
export interface Plan { code: string; name: string; description: string | null; monthlyPrice: number; annualPrice: number; currency: string; selfService: boolean; entitlements: Entitlement[] }
export interface Subscription { planCode: string; planName: string; status: string; billingCycle: BillingCycle | 'custom' | null; currentPeriodEnd: string | null; cancelsAtPeriodEnd: boolean; accessEndsAt: string | null; dynamicCodesUsed: number; entitlements: Entitlement[] }
export interface Invoice { id: number; number: string; date: string; dueDate: string | null; description: string; subtotal: number; taxAmount: number; total: number; currency: string; status: string; paymentInstructions: string | null; canPayOnline: boolean; paymentInReview: boolean; refundedAmount: number }
export interface PaymentSession { state: 'open' | 'processing' | 'paid' | 'review'; publicKey: string | null; orderId: string | null; amountMinor: number | null; currency: string | null; invoiceNumber: string | null }

export const billingApi = {
  checkout: (planCode: string, billingCycle: BillingCycle) => api.post<Invoice>('/billing/checkout', { planCode, billingCycle }),
  voidInvoice: (id: number) => api.post(`/billing/invoices/${id}/void`),
  /** The server decides the amount from the invoice. */
  startPayment: (invoiceId: number) => api.post<PaymentSession>(`/billing/invoices/${invoiceId}/online-payment`),
  confirmPayment: (invoiceId: number, a: RazorpayAnswer) => api.post<{ state: PaymentSession['state'] }>(`/billing/invoices/${invoiceId}/online-payment/confirm`, { orderId: a.razorpay_order_id, paymentId: a.razorpay_payment_id, signature: a.razorpay_signature }),
  cancel: () => api.post('/billing/subscription/cancel'),
};
export const usePlans = () => useQuery({ queryKey: ['billing', 'plans'], queryFn: () => api.get<Plan[]>('/billing/plans') });
export const useSubscription = (enabled = true) => useQuery({ queryKey: ['billing', 'subscription'], queryFn: () => api.get<Subscription>('/billing/subscription'), enabled });
export const useInvoices = (refetchInterval: number | false = false) => useQuery({ queryKey: ['billing', 'invoices'], queryFn: () => api.get<Invoice[]>('/billing/invoices'), refetchInterval });
