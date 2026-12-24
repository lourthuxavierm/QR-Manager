import type { Metadata } from 'next';
import { SafetyPage } from '../../../../features/platform/pages/SafetyPage';

export const metadata: Metadata = { title: 'Safety' };

export default function Page() {
  return <SafetyPage />;
}
