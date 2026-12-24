import type { Metadata } from 'next';
import { CreateQrCodePage } from '../../../../features/qr-codes/pages/CreateQrCodePage';

export const metadata: Metadata = { title: 'Create QR code' };

export default function Page() {
  return <CreateQrCodePage />;
}
