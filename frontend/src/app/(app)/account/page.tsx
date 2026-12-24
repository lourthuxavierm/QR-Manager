import type { Metadata } from 'next';
import { AccountPage } from '../../../features/account/pages/AccountPage';

export const metadata: Metadata = { title: 'My account' };

export default function Page() {
  return <AccountPage />;
}
