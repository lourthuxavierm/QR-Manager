import { notFound } from 'next/navigation';
import { QrCodeDetailPage } from '../../../../features/qr-codes/pages/QrCodeDetailPage';

export default async function Page({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  if (!/^\d{1,15}$/.test(id)) notFound();
  return <QrCodeDetailPage id={Number(id)} />;
}
