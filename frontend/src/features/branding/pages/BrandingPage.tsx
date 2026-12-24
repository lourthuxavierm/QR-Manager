'use client';

import { Tab, Tabs } from '@mui/material';
import { useState } from 'react';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { QueryBoundary } from '../../../shared/components/QueryBoundary/QueryBoundary';
import { useBranding } from '../api';
import { BrandForm } from '../components/BrandForm';
import { DomainsTab } from '../components/DomainsTab';

export function BrandingPage() {
  const [tab, setTab] = useState('domains');
  return (
    <>
      <PageHeader title="Domains and branding" description="Put your own domain in your QR codes, and your brand on the pages people see." />
      <Tabs value={tab} onChange={(_, v: string) => setTab(v)} sx={{ mb: 3, borderBottom: 1, borderColor: 'divider' }}>
        <Tab value="domains" label="Domains" />
        <Tab value="branding" label="Branding" />
      </Tabs>
      {tab === 'domains' ? <DomainsTab /> : <BrandingTab />}
    </>
  );
}

function BrandingTab() {
  return <QueryBoundary query={useBranding()}>{(branding) => <BrandForm key={branding.brand ? 'saved' : 'new'} branding={branding} />}</QueryBoundary>;
}
