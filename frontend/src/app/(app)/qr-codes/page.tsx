import type { Metadata } from 'next';
import { QrCodesPage } from '../../../features/qr-codes/pages/QrCodesPage';

export const metadata: Metadata = { title: 'My QR codes' };

export default function Page() {
  return <QrCodesPage />;
}
