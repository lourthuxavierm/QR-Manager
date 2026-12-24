import type { Metadata } from 'next';
import { SignupPage } from '../../../features/auth/pages/AuthPages';

export const metadata: Metadata = { title: 'Create an account' };

export default function Page() {
  return <SignupPage />;
}
