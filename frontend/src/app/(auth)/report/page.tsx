import type { Metadata } from 'next';
import { ReportPage } from '../../../features/auth/pages/AuthPages';

export const metadata: Metadata = { title: 'Report a QR code' };

export default function Page() {
  return <ReportPage />;
}
