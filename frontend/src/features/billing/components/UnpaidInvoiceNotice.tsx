import { Alert, Button, Typography } from '@mui/material';
import { formatMoney } from '../../../shared/utils/format';
import type { Invoice } from '../api';
import type { PaymentStatus } from '../useOnlinePayment';

interface Props { invoice: Invoice; status: PaymentStatus | null; canManage: boolean; onPay: () => void }

/** The unpaid invoice and the state of its payment. Without a gateway it shows how to pay by hand. */
export function UnpaidInvoiceNotice({ invoice, status, canManage, onPay }: Props) {
  const title = `Invoice ${invoice.number} for ${formatMoney(invoice.total, invoice.currency)}`;
  if (invoice.paymentInReview || status?.kind === 'review')
    return <Alert severity="warning" sx={{ mb: 2 }}>We received a payment for {title.replace('Invoice', 'invoice')} and are checking it. Don’t pay again. We will contact you.</Alert>;
  if (status?.kind === 'processing')
    return <Alert severity="info" role="status" sx={{ mb: 2 }}>Your payment for {title.replace('Invoice', 'invoice')} is being confirmed. This can take a few minutes. Your plan starts on its own, so you can close this page. Don’t pay again.</Alert>;

  const online = invoice.canPayOnline;
  const problem = status?.kind === 'failed' ? `The payment didn’t go through. ${status.message ?? ''}`.trim()
    : status?.kind === 'closed' ? 'You closed the payment window. If you already approved the payment, your plan starts on its own in a few minutes.' : null;
  return (
    <Alert severity={status?.kind === 'failed' ? 'error' : invoice.status === 'overdue' ? 'warning' : 'info'} sx={{ mb: 2, flexWrap: 'wrap', '& .MuiAlert-message': { flex: '1 1 220px' } }}
      action={online && canManage ? <Button variant="contained" size="small" loading={status?.kind === 'busy'} onClick={onPay}>{problem ? 'Try again' : 'Pay now'}</Button> : undefined}>
      {title} is waiting for payment. {online ? 'Your plan changes as soon as the payment arrives.' : 'Your plan changes when we confirm it.'} {online ? null : invoice.paymentInstructions}
      {problem ? <Typography variant="body2" role="status" sx={{ mt: 1 }}>{problem}</Typography> : null}
      {online && invoice.paymentInstructions ? <Typography variant="body2" sx={{ mt: 1 }}>To pay another way: {invoice.paymentInstructions}</Typography> : null}
    </Alert>
  );
}
