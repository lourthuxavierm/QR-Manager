'use client';

import { Autocomplete, Box, Button, Tab, Tabs, TextField } from '@mui/material';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { usePermission } from '../../../core/auth';
import { ConfirmDialog } from '../../../shared/components/ConfirmDialog/ConfirmDialog';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { QueryBoundary } from '../../../shared/components/QueryBoundary/QueryBoundary';
import { useDebounce } from '../../../shared/hooks/useDebounce';
import { useListState } from '../../../shared/hooks/useListState';
import { useSave } from '../../../shared/hooks/useSave';
import { formatDate } from '../../../shared/utils/format';
import { AnalyticsReport } from '../../analytics/components/AnalyticsReport';
import { useQrCodes } from '../../qr-codes/api';
import { QrCodeTable } from '../../qr-codes/components/QrCodeTable';
import type { QrCodeListItem } from '../../qr-codes/types';
import { campaignsApi, useCampaign } from '../api';
import type { Campaign } from '../api';
import { CampaignForm } from '../CampaignForm';

const REFRESH = ['campaigns', 'qr-codes', 'analytics', 'dashboard'];

export function CampaignDetailPage({ id }: { id: number }) {
  return <QueryBoundary query={useCampaign(id)}>{(campaign) => <Detail campaign={campaign} />}</QueryBoundary>;
}

function Detail({ campaign }: { campaign: Campaign }) {
  const router = useRouter();
  const list = useListState();
  const canManage = usePermission('campaign.manage');
  const canAnalyse = usePermission('analytics.view');
  const [tab, setTab] = useState('codes');
  const [open, setOpen] = useState<'edit' | 'add' | 'archive' | null>(null);
  const archive = useSave({ save: () => campaignsApi.changeStatus(campaign.id, 'archived'), refresh: REFRESH, success: 'Campaign archived.', onDone: () => router.push('/campaigns') });
  const remove = useSave({ save: (code: QrCodeListItem) => campaignsApi.removeCode(campaign.id, code.id), refresh: REFRESH });
  return (
    <>
      <PageHeader
        title={campaign.name} parents={[{ label: 'Campaigns', href: '/campaigns' }]}
        description={[campaign.description, campaign.startsAt || campaign.endsAt ? `${campaign.startsAt ? formatDate(campaign.startsAt) : 'Any time'} to ${campaign.endsAt ? formatDate(campaign.endsAt) : 'no end'}` : null].filter(Boolean).join(' · ') || undefined}
        actions={canManage ? <><Button color="error" onClick={() => setOpen('archive')}>Archive</Button><Button onClick={() => setOpen('edit')}>Edit</Button><Button variant="contained" onClick={() => setOpen('add')}>Add QR codes</Button></> : null}
      />
      {canAnalyse ? <Tabs value={tab} onChange={(_, v: string) => setTab(v)} sx={{ mb: 3, borderBottom: 1, borderColor: 'divider' }}><Tab value="codes" label={`QR codes (${campaign.qrCodeCount})`} /><Tab value="analytics" label="Analytics" /></Tabs> : null}
      {tab === 'codes' ? (
        <QrCodeTable list={list} filters={{ campaignId: campaign.id }}
          empty={{ title: 'No QR codes in this campaign', description: 'Add codes you already have.', action: canManage ? { label: 'Add QR codes', onClick: () => setOpen('add') } : undefined }}
          rowActions={canManage ? [{ label: 'Remove', onClick: (code) => remove.mutateAsync(code), successMessage: 'Removed from the campaign.' }] : undefined} />
      ) : <AnalyticsReport campaignId={campaign.id} />}
      {open === 'edit' ? <CampaignForm campaign={campaign} onClose={() => setOpen(null)} /> : null}
      {open === 'add' ? <AddCodes campaignId={campaign.id} onClose={() => setOpen(null)} /> : null}
      <ConfirmDialog open={open === 'archive'} danger title="Archive this campaign?" message={<><ErrorNotice error={archive.error} />Its QR codes keep working and stay in your library.</>} confirmLabel="Archive" loading={archive.isPending} onConfirm={() => archive.mutate()} onCancel={() => setOpen(null)} />
    </>
  );
}

function AddCodes({ campaignId, onClose }: { campaignId: number; onClose: () => void }) {
  const [search, setSearch] = useState('');
  const [chosen, setChosen] = useState<QrCodeListItem[]>([]);
  const { data, isFetching } = useQrCodes({ pageNumber: 1, pageSize: 50, search: useDebounce(search) || undefined });
  const save = useSave({ save: () => campaignsApi.addCodes(campaignId, chosen.map((c) => c.id)), refresh: REFRESH, success: 'QR codes added.', onDone: onClose });
  return (
    <FormDrawer open title="Add QR codes" submitLabel="Add" onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending} submitDisabled={!chosen.length}>
      <ErrorNotice error={save.error} />
      <Box sx={{ pt: 1 }}>
        <Autocomplete multiple disableCloseOnSelect loading={isFetching} options={data?.items ?? []} value={chosen} onChange={(_, v) => setChosen(v)} inputValue={search} onInputChange={(_, v, reason) => reason !== 'selectOption' && setSearch(v)}
          filterOptions={(o) => o} getOptionLabel={(c) => c.name} getOptionKey={(c) => c.id} isOptionEqualToValue={(a, b) => a.id === b.id} renderInput={(params) => <TextField {...params} label="QR codes" placeholder="Search by name" />} />
      </Box>
    </FormDrawer>
  );
}
