import type { Metadata } from 'next';
import { OrganizationPage } from '../../../features/organization/pages/OrganizationPage';

export const metadata: Metadata = { title: 'Organization profile' };

export default function Page() {
  return <OrganizationPage />;
}
