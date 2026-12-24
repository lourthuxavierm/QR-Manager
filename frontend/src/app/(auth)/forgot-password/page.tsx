import type { Metadata } from 'next';
import { ForgotPasswordPage } from '../../../features/auth/pages/AuthPages';

export const metadata: Metadata = { title: 'Reset your password' };

export default function Page() {
  return <ForgotPasswordPage />;
}
