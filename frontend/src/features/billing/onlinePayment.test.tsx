import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { api } from '../../core/api';
import { ApiRequestError } from '../../core/api/errors';
import { useAuthStore } from '../../core/auth';
import type { Invoice, PaymentSession } from './api';
import { BillingPage } from './pages/BillingPage';
import { loadRazorpay } from './razorpay';
import type { RazorpayAnswer } from './razorpay';

const answer: RazorpayAnswer = { razorpay_payment_id: 'pay_1', razorpay_order_id: 'order_1', razorpay_signature: 'sig' };
const session: PaymentSession = { state: 'open', publicKey: 'rzp_test_1', orderId: 'order_1', amountMinor: 49900, currency: 'INR', invoiceNumber: 'QRM-1-0001' };
const base: Invoice = { id: 7, number: 'QRM-1-0001', date: '2026-12-24', dueDate: null, description: 'Business', subtotal: 499, taxAmount: 0, total: 499, currency: 'INR', status: 'issued', paymentInstructions: 'Pay to account 1.', canPayOnline: true, paymentInReview: false, refundedAmount: 0 };
const user = { id: 1, name: 'Asha', email: 'a@example.com', organizationId: 2, organizationName: 'Asha Stores', isOwner: true, isPlatformAdmin: false, permissions: ['billing.view', 'billing.manage'], organizations: [] };

/** What the customer does in the payment window. */
type Act = (window: { pay: () => void; fail: (text: string) => void; close: () => void }) => void;
const opened = vi.fn();
function razorpay(act: Act) {
  window.Razorpay = class {
    private failed: ((r: { error?: { description?: string } }) => void) | null = null;
    private readonly options;
    constructor(options: ConstructorParameters<NonNullable<typeof window.Razorpay>>[0]) { this.options = options; }
    on(_: 'payment.failed', handler: (r: { error?: { description?: string } }) => void) { this.failed = handler; }
    open() {
      opened(this.options);
      act({ pay: () => this.options.handler(answer), fail: (description) => this.failed?.({ error: { description } }), close: () => this.options.modal.ondismiss() });
    }
  };
}

function show(invoice: Partial<Invoice>, post: (url: string) => unknown = () => session) {
  let current = { ...base, ...invoice };
  vi.spyOn(api, 'get').mockImplementation((url: string) => Promise.resolve((url.endsWith('invoices') ? [current] : url.endsWith('plans') ? [] : { planCode: 'FREE', planName: 'Free', status: 'active', entitlements: [] }) as never));
  const calls = vi.spyOn(api, 'post').mockImplementation(((url: string) => {
    try { return Promise.resolve(post(url)); } catch (error) { return Promise.reject(error as Error); }
  }) as typeof api.post);
  useAuthStore.getState().setSession('token', user);
  render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><BillingPage /></QueryClientProvider>);
  return { calls, set: (next: Partial<Invoice>) => { current = { ...current, ...next }; } };
}
const payNow = async () => fireEvent.click(await screen.findByRole('button', { name: 'Pay now' }));

describe('online payment', () => {
  beforeEach(() => opened.mockReset());
  afterEach(() => { vi.restoreAllMocks(); delete window.Razorpay; });

  it('shows the payment instructions when no gateway is configured', async () => {
    show({ canPayOnline: false });
    expect(await screen.findByText(/Pay to account 1/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Pay now' })).toBeNull();
    expect(document.querySelector('script[src*="razorpay"]')).toBeNull();
  });

  it('sends no amount, opens the server’s order and confirms the answer', async () => {
    razorpay((w) => w.pay());
    const page = show({}, (url) => {
      if (!url.endsWith('/confirm')) return session;
      page.set({ status: 'paid', canPayOnline: false });
      return { state: 'paid' };
    });
    await payNow();
    await waitFor(() => expect(page.calls).toHaveBeenCalledWith('/billing/invoices/7/online-payment/confirm', { orderId: 'order_1', paymentId: 'pay_1', signature: 'sig' }));
    expect(page.calls.mock.calls[0]).toEqual(['/billing/invoices/7/online-payment']);
    expect(opened.mock.calls[0]?.[0]).toMatchObject({ key: 'rzp_test_1', order_id: 'order_1', amount: 49900 });
    await waitFor(() => expect(screen.queryByText(/waiting for payment/)).toBeNull());
  });

  it.each([
    ['the gateway has not confirmed yet', () => ({ state: 'processing' })],
    ['the connection is lost after paying', () => { throw new ApiRequestError('No connection', undefined); }],
  ])('asks not to pay again when %s', async (_, confirm) => {
    razorpay((w) => w.pay());
    show({}, (url) => (url.endsWith('/confirm') ? confirm() : session));
    await payNow();
    expect(await screen.findByText(/is being confirmed/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /pay now|try again/i })).toBeNull();
  });

  it('explains a closed window and a failed payment, and lets the customer try again', async () => {
    razorpay((w) => w.close());
    show({});
    await payNow();
    expect(await screen.findByText(/You closed the payment window/)).toBeInTheDocument();
    razorpay((w) => { w.fail('Your bank declined it.'); w.close(); });
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByText(/didn’t go through. Your bank declined it./)).toBeInTheDocument();
  });

  it('hides the button while a payment is checked', async () => {
    show({ paymentInReview: true });
    expect(await screen.findByText(/are checking it. Don’t pay again/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Pay now' })).toBeNull();
  });

  it('loads the script once, and again after a failure', async () => {
    const first = loadRazorpay();
    expect(loadRazorpay()).toBe(first);
    const tags = () => document.querySelectorAll<HTMLScriptElement>('script[src="https://checkout.razorpay.com/v1/checkout.js"]');
    expect(tags()).toHaveLength(1);
    tags()[0]?.dispatchEvent(new Event('error'));
    await expect(first).rejects.toThrow(/can’t be loaded/);
    expect(tags()).toHaveLength(0);
    const second = loadRazorpay();
    razorpay(() => undefined);
    tags()[0]?.dispatchEvent(new Event('load'));
    await expect(second).resolves.toBeUndefined();
  });
});
