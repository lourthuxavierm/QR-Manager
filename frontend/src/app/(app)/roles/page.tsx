import type { Metadata } from 'next';
import { RolesPage } from '../../../features/organization/pages/RolesPage';

export const metadata: Metadata = { title: 'Roles' };

export default function Page() {
  return <RolesPage />;
}
