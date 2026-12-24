'use client';

import { Box, MenuItem, TextField } from '@mui/material';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { usePermission } from '../../../core/auth';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { SearchBox } from '../../../shared/components/SearchBox/SearchBox';
import { useListState } from '../../../shared/hooks/useListState';
import { useTags } from '../api';
import { BranchSelect } from '../components/AssignmentFields';
import { QrCodeTable } from '../components/QrCodeTable';
import type { QrMode, QrStatus } from '../types';

export function QrCodesPage() {
  const router = useRouter();
  const list = useListState();
  const canCreate = usePermission('qr.create');
  const [mode, setMode] = useState<QrMode | ''>('');
  const [status, setStatus] = useState<QrStatus | ''>('');
  const [branchId, setBranchId] = useState<number | null>(null);
  const [tag, setTag] = useState('');
  const { data: tags } = useTags();
  const filtered = !!(list.search || mode || status || branchId || tag);
  const filter = <T,>(set: (value: T) => void) => (value: T) => { set(value); list.handlePageChange(0); };

  return (
    <>
      <PageHeader title="My QR codes" />
      <Box sx={{ display: 'flex', gap: 1.5, flexWrap: 'wrap', mb: 2 }}>
        <SearchBox label="Search by name or short link" value={list.search} onChange={list.setSearch} />
        <TextField select label="Kind" value={mode} onChange={(e) => filter(setMode)(e.target.value as QrMode | '')} sx={{ minWidth: 130 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
          <MenuItem value="">All</MenuItem><MenuItem value="static">Static</MenuItem><MenuItem value="dynamic">Dynamic</MenuItem>
        </TextField>
        <TextField select label="Status" value={status} onChange={(e) => filter(setStatus)(e.target.value as QrStatus | '')} sx={{ minWidth: 150 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
          <MenuItem value="">Not archived</MenuItem><MenuItem value="active">Active</MenuItem><MenuItem value="paused">Paused</MenuItem><MenuItem value="blocked">Blocked</MenuItem><MenuItem value="archived">Archived</MenuItem>
        </TextField>
        <BranchSelect value={branchId} onChange={filter(setBranchId)} emptyLabel="All" />
        {tags?.length ? (
          <TextField select label="Tag" value={tag} onChange={(e) => filter(setTag)(e.target.value)} sx={{ minWidth: 130 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
            <MenuItem value="">All</MenuItem>{tags.map((t) => <MenuItem key={t} value={t}>{t}</MenuItem>)}
          </TextField>
        ) : null}
      </Box>
      <QrCodeTable
        list={list}
        filters={{ mode: mode || undefined, status: status || undefined, branchId: branchId ?? undefined, tag: tag || undefined }}
        empty={filtered ? { title: 'No matching QR codes', description: 'Try other filters.' }
          : { title: 'No QR codes yet', description: 'Create your first code. Static codes are free.', action: canCreate ? { label: 'Create QR code', onClick: () => router.push('/qr-codes/new') } : undefined }}
      />
    </>
  );
}
