import type { Metadata } from 'next';
import { BranchesPage } from '../../../features/organization/pages/BranchesPage';

export const metadata: Metadata = { title: 'Branches' };

export default function Page() {
  return <BranchesPage />;
}
