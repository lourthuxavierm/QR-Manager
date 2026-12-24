import type { Metadata } from 'next';
import { BrandingPage } from '../../../features/branding/pages/BrandingPage';

export const metadata: Metadata = { title: 'Domains and branding' };

export default function Page() {
  return <BrandingPage />;
}
