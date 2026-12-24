import type { Metadata } from 'next';
import { ConfirmSignupPage } from '../../../../features/auth/pages/AuthPages';

export const metadata: Metadata = { title: 'Choose a password' };

export default function Page() {
  return <ConfirmSignupPage />;
}
