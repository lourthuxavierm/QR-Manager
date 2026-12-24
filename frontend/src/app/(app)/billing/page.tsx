import type { Metadata } from 'next';
import { BillingPage } from '../../../features/billing/pages/BillingPage';

export const metadata: Metadata = { title: 'Billing' };

export default function Page() {
  return <BillingPage />;
}
