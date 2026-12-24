import {
  Box,
  Button,
  Checkbox,
  FormControlLabel,
  Menu,
  MenuItem,
  Paper,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TablePagination,
  TableRow,
  TableSortLabel,
  Typography,
} from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import DownloadIcon from '@mui/icons-material/DownloadOutlined';
import ViewColumnIcon from '@mui/icons-material/ViewColumnOutlined';
import { useMemo, useState } from 'react';
import { downloadCsv, toCsv } from '../../utils/csv';
import type { CsvValue } from '../../utils/csv';
import type { ReactNode } from 'react';
import { LoadingSpinner } from '../LoadingSpinner/LoadingSpinner';
import { EmptyState } from '../EmptyState/EmptyState';
import { getErrorMessage, getErrorStatus } from '../../../core/api/errors';

export interface Column<T> {
  id: string;
  label: string;
  sortable?: boolean;
  /** Value used for client-side sorting; without it a sortable column sorts only on the server. */
  sortValue?: (row: T) => string | number | Date | null | undefined;
  align?: 'left' | 'center' | 'right';
  render: (row: T) => ReactNode;
  width?: number | string;
  /** Value written to CSV export; falls back to `sortValue`. Columns with neither are left out of the file. */
  exportValue?: (row: T) => CsvValue;
  /** Set false to keep the column out of the Columns menu (always shown). */
  hideable?: boolean;
}

export interface SortState {
  by: string;
  direction: 'asc' | 'desc';
}

function toSxArray(sx: SxProps<Theme> | undefined) {
  if (!sx) return [];
  return Array.isArray(sx) ? sx : [sx];
}

function compareValues(a: unknown, b: unknown) {
  if (a == null) return b == null ? 0 : 1;
  if (b == null) return -1;
  if (a instanceof Date && b instanceof Date) return a.getTime() - b.getTime();
  if (typeof a === 'number' && typeof b === 'number') return a - b;
  return String(a).localeCompare(String(b), undefined, { numeric: true, sensitivity: 'base' });
}

export interface BulkAction<T> {
  label: string;
  onClick: (rows: T[]) => void | Promise<void>;
  variant?: 'text' | 'outlined' | 'contained';
  color?: 'primary' | 'secondary' | 'success' | 'error' | 'info' | 'warning';
  disabled?: boolean;
}

interface Props<T> {
  columns: Column<T>[];
  rows: T[];
  loading?: boolean;
  totalCount?: number;
  page?: number;
  pageSize?: number;
  onPageChange?: (page: number) => void;
  onPageSizeChange?: (size: number) => void;
  onRowClick?: (row: T) => void;
  /** Extra row styling, e.g. to highlight rows that need attention. */
  getRowSx?: (row: T) => SxProps<Theme> | undefined;
  getRowKey: (row: T) => string | number;
  emptyTitle?: string;
  emptyDescription?: string;
  /** Action in the empty state, e.g. "Create QR code". */
  emptyAction?: { label: string; onClick: () => void };
  /** Load error. A 403 shows the permission-denied state; anything else shows the error with a retry. */
  error?: unknown;
  onRetry?: () => void;
  selectedRowKeys?: Array<string | number>;
  onSelectedRowKeysChange?: (keys: Array<string | number>) => void;
  bulkActions?: BulkAction<T>[];
  isRowSelectable?: (row: T) => boolean;
  selectionLabel?: string;
  /** Controlled sort. With `onSortChange` the caller sorts (server); without it rows are sorted here. */
  sort?: SortState | null;
  onSortChange?: (sort: SortState) => void;
  /** Shows a Columns menu to hide/show columns. With a key, the choice is kept in this browser. */
  columnsMenu?: boolean;
  columnVisibilityKey?: string;
  /** CSV file name for "Export CSV" (default: export.csv). Pass `onExport` to export the full result on the server. */
  exportFileName?: string;
  /** "Export CSV" of the rows shown is on for every table; set false to hide it. */
  exportable?: boolean;
  onExport?: () => void;
}

function readHidden(key: string | undefined): string[] {
  if (!key) return [];
  try {
    const raw = localStorage.getItem(`qrmanager.columns.${key}`);
    const parsed: unknown = raw ? JSON.parse(raw) : [];
    return Array.isArray(parsed) ? parsed.filter((v): v is string => typeof v === 'string') : [];
  } catch {
    return [];
  }
}

function writeHidden(key: string | undefined, hidden: string[]) {
  if (!key) return;
  try {
    localStorage.setItem(`qrmanager.columns.${key}`, JSON.stringify(hidden));
  } catch {
    // Storage blocked (private mode): the choice lasts for this visit only.
  }
}

export function DataTable<T>({
  columns,
  rows,
  loading = false,
  totalCount = 0,
  page = 0,
  pageSize = 25,
  onPageChange,
  onPageSizeChange,
  onRowClick,
  getRowSx,
  getRowKey,
  emptyTitle,
  emptyDescription,
  emptyAction,
  error,
  onRetry,
  selectedRowKeys,
  onSelectedRowKeysChange,
  bulkActions = [],
  isRowSelectable,
  selectionLabel,
  sort: sortProp,
  onSortChange,
  columnsMenu = false,
  columnVisibilityKey,
  exportFileName,
  exportable = true,
  onExport,
}: Props<T>) {
  const [hiddenIds, setHiddenIds] = useState<string[]>(() => readHidden(columnVisibilityKey));
  const [columnsAnchor, setColumnsAnchor] = useState<HTMLElement | null>(null);
  const visibleColumns = columns.filter((col) => col.hideable === false || !hiddenIds.includes(col.id));

  const toggleColumn = (id: string) => {
    const next = hiddenIds.includes(id) ? hiddenIds.filter((h) => h !== id) : [...hiddenIds, id];
    setHiddenIds(next);
    writeHidden(columnVisibilityKey, next);
  };
  const [localSort, setLocalSort] = useState<SortState | null>(null);
  const sort = onSortChange ? sortProp ?? null : localSort;

  const sortedRows = useMemo(() => {
    if (onSortChange || !sort) return rows;
    const column = columns.find((col) => col.id === sort.by);
    if (!column?.sortValue) return rows;
    const factor = sort.direction === 'asc' ? 1 : -1;
    return [...rows].sort((a, b) => factor * compareValues(column.sortValue!(a), column.sortValue!(b)));
  }, [rows, columns, sort, onSortChange]);

  const handleSort = (columnId: string) => {
    const next: SortState = {
      by: columnId,
      direction: sort?.by === columnId && sort.direction === 'asc' ? 'desc' : 'asc',
    };
    if (onSortChange) onSortChange(next);
    else setLocalSort(next);
  };

  if (loading) return <LoadingSpinner />;
  if (error) {
    if (getErrorStatus(error) === 403) {
      return <EmptyState title="You do not have access to these records" description="Your role does not include permission to view this list. Ask an administrator if you need access." />;
    }
    return (
      <EmptyState
        title="Could not load records"
        description={getErrorMessage(error, 'The request failed. Check your connection and try again.')}
        action={onRetry ? { label: 'Try again', onClick: onRetry } : undefined}
      />
    );
  }
  if (!rows.length) return <EmptyState title={emptyTitle} description={emptyDescription} action={emptyAction} />;

  const exportCsv = () => {
    if (onExport) {
      onExport();
      return;
    }
    // A column without an export or sort value exports its rendered text when that is plain text or a number.
    const plain = (col: Column<T>, row: T): CsvValue => {
      if (col.exportValue) return col.exportValue(row);
      if (col.sortValue) return col.sortValue(row);
      const rendered = col.render(row);
      return typeof rendered === 'string' || typeof rendered === 'number' ? rendered : null;
    };
    const exportCols = visibleColumns.filter((col) => col.id !== 'actions');
    const csv = toCsv(
      exportCols.map((col) => col.label),
      sortedRows.map((row) => exportCols.map((col) => plain(col, row))),
    );
    downloadCsv(exportFileName ?? 'export', csv);
  };
  const canExport = exportable && (!!exportFileName || !!onExport || columns.some((col) => col.id !== 'actions'));
  const showToolbar = columnsMenu || canExport;
  const hideableColumns = columns.filter((col) => col.hideable !== false && col.id !== 'actions');

  const selectionEnabled = !!selectedRowKeys && !!onSelectedRowKeysChange;
  const selectableRows = selectionEnabled
    ? rows.filter((row) => (isRowSelectable ? isRowSelectable(row) : true))
    : [];
  const selectedRows = selectionEnabled
    ? rows.filter((row) => selectedRowKeys.includes(getRowKey(row)))
    : [];
  const selectedCount = selectedRows.length;
  const allSelected = selectableRows.length > 0 && selectedCount === selectableRows.length;
  const someSelected = selectedCount > 0 && selectedCount < selectableRows.length;

  const toggleRow = (row: T) => {
    if (!selectionEnabled) return;
    const key = getRowKey(row);
    if (selectedRowKeys.includes(key)) {
      onSelectedRowKeysChange(selectedRowKeys.filter((existing) => existing !== key));
      return;
    }
    onSelectedRowKeysChange([...selectedRowKeys, key]);
  };

  const toggleAll = () => {
    if (!selectionEnabled) return;
    if (allSelected) {
      onSelectedRowKeysChange([]);
      return;
    }
    onSelectedRowKeysChange(selectableRows.map((row) => getRowKey(row)));
  };

  return (
    <Paper variant="outlined" sx={{ borderRadius: 2, overflow: 'hidden' }}>
      {selectionEnabled && selectedCount > 0 ? (
        <Box sx={{ px: 2, py: 1.5, borderBottom: '1px solid', borderColor: 'divider', display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 2, flexWrap: 'wrap', bgcolor: 'rgba(25, 118, 210, 0.04)' }}>
          <Typography variant="body2" sx={{ fontWeight: 700 }}>
            {selectionLabel ?? `${selectedCount} selected`}
          </Typography>
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
            {bulkActions.map((action) => (
              <Button
                key={action.label}
                size="small"
                variant={action.variant ?? 'outlined'}
                color={action.color ?? 'primary'}
                disabled={action.disabled}
                onClick={() => action.onClick(selectedRows)}
              >
                {action.label}
              </Button>
            ))}
            <Button size="small" onClick={() => onSelectedRowKeysChange([])}>
              Clear
            </Button>
          </Box>
        </Box>
      ) : null}
      {showToolbar ? (
        <Box sx={{ px: 1.5, py: 1, display: 'flex', justifyContent: 'flex-end', gap: 1, borderBottom: '1px solid', borderColor: 'divider' }}>
          {columnsMenu ? (
            <Button size="small" startIcon={<ViewColumnIcon />} aria-haspopup="menu" aria-expanded={Boolean(columnsAnchor)} onClick={(e) => setColumnsAnchor(e.currentTarget)}>
              Columns
            </Button>
          ) : null}
          {canExport ? (
            <Button size="small" startIcon={<DownloadIcon />} onClick={exportCsv}>Export CSV</Button>
          ) : null}
          <Menu anchorEl={columnsAnchor} open={Boolean(columnsAnchor)} onClose={() => setColumnsAnchor(null)}>
            {hideableColumns.map((col) => (
              <MenuItem key={col.id} dense onClick={() => toggleColumn(col.id)}>
                <FormControlLabel
                  sx={{ pointerEvents: 'none', m: 0 }}
                  control={<Checkbox size="small" checked={!hiddenIds.includes(col.id)} disabled={!hiddenIds.includes(col.id) && visibleColumns.filter((c) => c.hideable !== false && c.id !== 'actions').length === 1} />}
                  label={col.label}
                />
              </MenuItem>
            ))}
          </Menu>
        </Box>
      ) : null}
      <TableContainer>
        <Table size="small">
          <TableHead>
            <TableRow>
              {selectionEnabled ? (
                <TableCell padding="checkbox">
                  <Checkbox
                    checked={allSelected}
                    indeterminate={someSelected}
                    onChange={toggleAll}
                    slotProps={{ input: { 'aria-label': 'Select all rows' } }}
                  />
                </TableCell>
              ) : null}
              {visibleColumns.map((col) => (
                <TableCell
                  key={col.id}
                  align={col.align ?? 'left'}
                  width={col.width}
                  sortDirection={sort?.by === col.id ? sort.direction : false}
                >
                  {col.sortable ? (
                    <TableSortLabel
                      active={sort?.by === col.id}
                      direction={sort?.by === col.id ? sort.direction : 'asc'}
                      onClick={() => handleSort(col.id)}
                    >
                      {col.label}
                    </TableSortLabel>
                  ) : col.label}
                </TableCell>
              ))}
            </TableRow>
          </TableHead>
          <TableBody>
            {sortedRows.map((row) => {
              const rowKey = getRowKey(row);
              const rowSelectable = isRowSelectable ? isRowSelectable(row) : true;
              const rowSelected = selectionEnabled ? selectedRowKeys.includes(rowKey) : false;

              return (
                <TableRow
                  key={rowKey}
                  hover
                  selected={rowSelected}
                  onClick={onRowClick ? () => onRowClick(row) : undefined}
                  sx={[onRowClick ? { cursor: 'pointer' } : {}, ...toSxArray(getRowSx?.(row))]}
                >
                  {selectionEnabled ? (
                    <TableCell padding="checkbox" onClick={(event) => event.stopPropagation()}>
                      <Checkbox
                        checked={rowSelected}
                        disabled={!rowSelectable}
                        onChange={() => toggleRow(row)}
                        slotProps={{ input: { 'aria-label': `Select row ${rowKey}` } }}
                      />
                    </TableCell>
                  ) : null}
                  {visibleColumns.map((col) => (
                    <TableCell key={col.id} align={col.align ?? 'left'}>
                      {col.render(row)}
                    </TableCell>
                  ))}
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      </TableContainer>
      {onPageChange ? (
        <Box sx={{ borderTop: '1px solid', borderColor: 'divider' }}>
          <TablePagination
            component="div"
            count={totalCount}
            page={page}
            rowsPerPage={pageSize}
            onPageChange={(_, p) => onPageChange(p)}
            onRowsPerPageChange={(e) => onPageSizeChange?.(Number(e.target.value))}
            rowsPerPageOptions={[10, 25, 50, 100]}
          />
        </Box>
      ) : null}
    </Paper>
  );
}
