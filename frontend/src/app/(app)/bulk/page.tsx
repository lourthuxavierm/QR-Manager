import type { Metadata } from 'next';
import { BulkPage } from '../../../features/bulk/pages/BulkPage';

export const metadata: Metadata = { title: 'Bulk generation' };

export default function Page() {
  return <BulkPage />;
}
