'use client';

import { Box, Chip, Link, Typography } from '@mui/material';
import NextLink from 'next/link';
import { DataTable } from '../../../shared/components/DataTable/DataTable';
import type { Column } from '../../../shared/components/DataTable/DataTable';
import { RowActions } from '../../../shared/components/RowActions/RowActions';
import type { RowAction } from '../../../shared/components/RowActions/RowActions';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import type { ListState } from '../../../shared/hooks/useListState';
import { formatDate, formatNumber } from '../../../shared/utils/format';
import { useQrCodes } from '../api';
import { CONTENT_TYPES } from '../contentFields';
import type { QrCodeListItem, QrCodeQuery } from '../types';

interface Props {
  list: ListState;
  filters: Partial<QrCodeQuery>;
  empty: { title: string; description?: string; action?: { label: string; onClick: () => void } };
  rowActions?: RowAction<QrCodeListItem>[];
}

const COLUMNS: Column<QrCodeListItem>[] = [
  {
    id: 'name', label: 'Name', hideable: false, exportValue: (c) => c.name,
    render: (c) => (
      <Box sx={{ maxWidth: 340 }}>
        <Link component={NextLink} href={`/qr-codes/${c.id}`} underline="hover" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>{c.name}</Link>
        {c.destinationUrl ? <Typography variant="body2" color="textSecondary" noWrap>{c.destinationUrl}</Typography> : null}
        {c.tags.length ? <Box sx={{ display: 'flex', gap: 0.5, flexWrap: 'wrap', mt: 0.5 }}>{c.tags.map((t) => <Chip key={t} label={t} size="small" sx={{ height: 20, fontWeight: 500 }} />)}</Box> : null}
      </Box>
    ),
  },
  { id: 'type', label: 'Type', exportValue: (c) => CONTENT_TYPES[c.type].label, render: (c) => CONTENT_TYPES[c.type].label },
  { id: 'mode', label: 'Kind', exportValue: (c) => c.mode, render: (c) => (c.mode === 'dynamic' ? 'Dynamic' : 'Static') },
  { id: 'status', label: 'Status', exportValue: (c) => c.status, render: (c) => <StatusChip status={c.status} /> },
  { id: 'branch', label: 'Branch', exportValue: (c) => c.branchName, render: (c) => c.branchName ?? '—' },
  { id: 'scans', label: 'Scans', align: 'right', exportValue: (c) => (c.mode === 'dynamic' ? c.scans : null), render: (c) => (c.mode === 'dynamic' ? formatNumber(c.scans) : '—') },
  { id: 'created', label: 'Created', exportValue: (c) => c.createdAt, render: (c) => <Box sx={{ whiteSpace: 'nowrap' }}>{formatDate(c.createdAt)}</Box> },
];

export function QrCodeTable({ list, filters, empty, rowActions }: Props) {
  const { data, isLoading, error, refetch } = useQrCodes({ pageNumber: list.page + 1, pageSize: list.pageSize, search: list.query.search, ...filters });
  return (
    <DataTable
      columns={rowActions ? [...COLUMNS, { id: 'actions', label: 'Actions', align: 'right', render: (row) => <RowActions row={row} actions={rowActions} /> }] : COLUMNS}
      rows={data?.items ?? []} loading={isLoading} error={error} onRetry={() => void refetch()} getRowKey={(c) => c.id}
      totalCount={data?.totalCount} page={list.page} pageSize={list.pageSize} onPageChange={list.handlePageChange} onPageSizeChange={list.handlePageSizeChange}
      columnsMenu columnVisibilityKey="qr-codes" exportFileName="qr-codes" emptyTitle={empty.title} emptyDescription={empty.description} emptyAction={empty.action}
    />
  );
}
