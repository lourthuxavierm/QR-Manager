import { notFound } from 'next/navigation';
import { CampaignDetailPage } from '../../../../features/campaigns/pages/CampaignDetailPage';

export default async function Page({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  if (!/^\d{1,15}$/.test(id)) notFound();
  return <CampaignDetailPage id={Number(id)} />;
}
