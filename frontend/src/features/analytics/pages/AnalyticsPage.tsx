'use client';

import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { AnalyticsReport } from '../components/AnalyticsReport';

export function AnalyticsPage() {
  return <><PageHeader title="Analytics" description="Scans of your dynamic QR codes. Static codes can’t be counted." /><AnalyticsReport /></>;
}
