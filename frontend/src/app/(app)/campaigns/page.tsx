import type { Metadata } from 'next';
import { CampaignsPage } from '../../../features/campaigns/pages/CampaignsPage';

export const metadata: Metadata = { title: 'Campaigns' };

export default function Page() {
  return <CampaignsPage />;
}
