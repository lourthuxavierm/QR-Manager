import type { Metadata } from 'next';
import { ResetPasswordPage } from '../../../features/auth/pages/AuthPages';

export const metadata: Metadata = { title: 'Choose a new password' };

export default function Page() {
  return <ResetPasswordPage />;
}
