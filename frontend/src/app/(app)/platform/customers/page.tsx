import type { Metadata } from 'next';
import { CustomersPage } from '../../../../features/platform/pages/CustomersPage';

export const metadata: Metadata = { title: 'Customers' };

export default function Page() {
  return <CustomersPage />;
}
