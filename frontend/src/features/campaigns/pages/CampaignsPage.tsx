'use client';

import { Box, Button, Link } from '@mui/material';
import NextLink from 'next/link';
import { useState } from 'react';
import { usePermission } from '../../../core/auth';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { SearchBox } from '../../../shared/components/SearchBox/SearchBox';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import { useListState } from '../../../shared/hooks/useListState';
import { formatDate, formatNumber } from '../../../shared/utils/format';
import { useCampaigns } from '../api';
import { CampaignForm } from '../CampaignForm';

export function CampaignsPage() {
  const list = useListState();
  const canManage = usePermission('campaign.manage');
  const [creating, setCreating] = useState(false);
  const { data, isLoading, error, refetch } = useCampaigns({ pageNumber: list.page + 1, pageSize: list.pageSize, search: list.query.search });
  return (
    <>
      <PageHeader title="Campaigns" description="Group QR codes to measure them together." actions={canManage ? <Button variant="contained" onClick={() => setCreating(true)}>New campaign</Button> : null} />
      <Box sx={{ mb: 2 }}><SearchBox label="Search campaigns" value={list.search} onChange={list.setSearch} /></Box>
      <DataTable
        rows={data?.items ?? []} loading={isLoading} error={error} onRetry={() => void refetch()} getRowKey={(c) => c.id} exportFileName="campaigns"
        totalCount={data?.totalCount} page={list.page} pageSize={list.pageSize} onPageChange={list.handlePageChange} onPageSizeChange={list.handlePageSizeChange}
        emptyTitle={list.search ? 'No matching campaigns' : 'No campaigns yet'} emptyDescription={list.search ? 'Try another name.' : 'Create one for a festival, a launch or a print run.'}
        columns={[
          { id: 'name', label: 'Name', exportValue: (c) => c.name, render: (c) => <Link component={NextLink} href={`/campaigns/${c.id}`} underline="hover" sx={{ fontWeight: 600 }}>{c.name}</Link> },
          { id: 'dates', label: 'Dates', exportValue: (c) => `${c.startsAt ?? ''} ${c.endsAt ?? ''}`.trim(), render: (c) => (c.startsAt || c.endsAt ? `${c.startsAt ? formatDate(c.startsAt) : 'Any time'} to ${c.endsAt ? formatDate(c.endsAt) : 'no end'}` : 'No dates') },
          { id: 'branch', label: 'Branch', exportValue: (c) => c.branchName, render: (c) => c.branchName ?? 'Whole organization' },
          { id: 'status', label: 'Status', exportValue: (c) => c.status, render: (c) => <StatusChip status={c.status} /> },
          { id: 'codes', label: 'QR codes', align: 'right', exportValue: (c) => c.qrCodeCount, render: (c) => formatNumber(c.qrCodeCount) },
          { id: 'scans', label: 'Scans', align: 'right', exportValue: (c) => c.scans, render: (c) => formatNumber(c.scans) },
        ]}
      />
      {creating ? <CampaignForm campaign={null} onClose={() => setCreating(false)} /> : null}
    </>
  );
}
