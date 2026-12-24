import { useQueryClient } from '@tanstack/react-query';
import { useCallback, useRef, useState } from 'react';
import { ApiRequestError, getErrorMessage } from '../../core/api/errors';
import { useNotify } from '../../shared/hooks/useNotify';
import { billingApi } from './api';
import type { Invoice } from './api';
import { loadRazorpay, openCheckout } from './razorpay';

export interface PaymentStatus { invoiceId: number; kind: 'busy' | 'processing' | 'review' | 'closed' | 'failed'; message?: string }

/** Pays one invoice online: order from the server, payment window, then the server checks the result with the gateway. */
export function useOnlinePayment() {
  const client = useQueryClient();
  const notify = useNotify();
  const running = useRef(false);
  const [status, setStatus] = useState<PaymentStatus | null>(null);

  const pay = useCallback(async (invoice: Pick<Invoice, 'id'>) => {
    if (running.current) return;
    running.current = true;
    const show = (kind: PaymentStatus['kind'], message?: string) => setStatus({ invoiceId: invoice.id, kind, message });
    const finish = (state: string) => {
      if (state === 'paid') { setStatus(null); notify.success('Payment received. Your plan is active.'); }
      else show(state === 'review' ? 'review' : 'processing');
    };
    show('busy');
    try {
      // The script first: an order is only made when the window can open.
      await loadRazorpay();
      const session = await billingApi.startPayment(invoice.id);
      if (session.state !== 'open') { finish(session.state); return; }
      const outcome = await openCheckout(session);
      if (outcome.kind === 'closed') { show(outcome.failure ? 'failed' : 'closed', outcome.failure ?? undefined); return; }
      try {
        finish((await billingApi.confirmPayment(invoice.id, outcome.answer)).state);
      } catch (error) {
        // The money may be paid. Unless the server refused the answer, the gateway tells it directly.
        if (error instanceof ApiRequestError && error.status === 400) show('failed', error.message);
        else show('processing');
      }
    } catch (error) {
      show('failed', getErrorMessage(error));
    } finally {
      running.current = false;
      await Promise.all(['billing', 'dashboard'].map((key) => client.invalidateQueries({ queryKey: [key] })));
    }
  }, [client, notify]);

  return { status, pay };
}
