import type { Metadata } from 'next';
import { AcceptInvitePage } from '../../../features/auth/pages/AuthPages';

export const metadata: Metadata = { title: 'Join an organization' };

export default function Page() {
  return <AcceptInvitePage />;
}
