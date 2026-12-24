import type { Metadata } from 'next';
import { PaymentsPage } from '../../../../features/platform/pages/PaymentsPage';

export const metadata: Metadata = { title: 'Payments' };

export default function Page() {
  return <PaymentsPage />;
}
