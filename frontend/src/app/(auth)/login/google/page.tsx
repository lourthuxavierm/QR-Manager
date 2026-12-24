import type { Metadata } from 'next';
import { GoogleSignInPage } from '../../../../features/auth/pages/GoogleSignInPage';

export const metadata: Metadata = { title: 'Sign in with Google' };

export default function Page() {
  return <GoogleSignInPage />;
}
