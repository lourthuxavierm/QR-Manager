import type { PaymentSession } from './api';

const SCRIPT = 'https://checkout.razorpay.com/v1/checkout.js';

export interface RazorpayAnswer { razorpay_payment_id: string; razorpay_order_id: string; razorpay_signature: string }
interface RazorpayOptions {
  key: string; order_id: string; amount: number; currency: string; name: string; description: string; theme: { color: string };
  handler: (answer: RazorpayAnswer) => void;
  modal: { ondismiss: () => void; confirm_close: boolean };
}
interface RazorpayWindow { open: () => void; on: (event: 'payment.failed', handler: (response: { error?: { description?: string } }) => void) => void }
declare global {
  interface Window { Razorpay?: new (options: RazorpayOptions) => RazorpayWindow }
}

export type CheckoutOutcome = { kind: 'paid'; answer: RazorpayAnswer } | { kind: 'closed'; failure: string | null };

let loading: Promise<void> | null = null;

/** Loads the payment script the first time someone pays. No other page contacts Razorpay. */
export function loadRazorpay(): Promise<void> {
  if (window.Razorpay) return Promise.resolve();
  loading ??= new Promise<void>((resolve, reject) => {
    const script = document.createElement('script');
    const fail = () => {
      script.remove();
      loading = null;
      reject(new Error('The payment window can’t be loaded. Check your connection or turn off your ad blocker, then try again.'));
    };
    script.src = SCRIPT;
    script.async = true;
    script.onload = () => (window.Razorpay ? resolve() : fail());
    script.onerror = fail;
    document.head.appendChild(script);
  });
  return loading;
}

/** Opens the payment window and waits until the customer has paid or closed it. A failed attempt can be repeated inside the window. */
export function openCheckout(session: PaymentSession): Promise<CheckoutOutcome> {
  return new Promise((resolve, reject) => {
    if (!window.Razorpay || !session.publicKey || !session.orderId || !session.amountMinor || !session.currency) {
      reject(new Error('The payment window can’t be opened.'));
      return;
    }
    let failure: string | null = null;
    const checkout = new window.Razorpay({
      key: session.publicKey, order_id: session.orderId, amount: session.amountMinor, currency: session.currency,
      name: 'Antony QR Manager', description: `Invoice ${session.invoiceNumber ?? ''}`.trim(), theme: { color: '#1677FF' },
      handler: (answer) => resolve({ kind: 'paid', answer }),
      modal: { confirm_close: true, ondismiss: () => resolve({ kind: 'closed', failure }) },
    });
    checkout.on('payment.failed', (response) => { failure = response.error?.description ?? 'The payment failed.'; });
    checkout.open();
  });
}
