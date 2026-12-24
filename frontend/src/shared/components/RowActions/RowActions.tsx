import { useState } from 'react';
import type { MouseEvent } from 'react';
import { Box, Button, IconButton, Menu, MenuItem } from '@mui/material';
import MoreVertIcon from '@mui/icons-material/MoreVert';
import { useAuthStore } from '../../../core/auth';
import { getErrorMessage } from '../../../core/api/errors';
import { useNotify } from '../../hooks/useNotify';
import { ConfirmDialog } from '../ConfirmDialog/ConfirmDialog';

type Text<T> = string | ((row: T) => string);

export interface RowAction<T> {
  label: string;
  onClick: (row: T) => unknown;
  /** Hide the action for this row (e.g. Deactivate on an inactive record). */
  hidden?: (row: T) => boolean;
  /** Permission code required to see the action. */
  permission?: string;
  color?: 'primary' | 'error' | 'warning' | 'success';
  /** Ask before running. */
  confirm?: { title: string; message: Text<T>; confirmLabel?: string };
  /** Toast after `onClick` resolves. */
  successMessage?: Text<T>;
  /** Toast fallback when `onClick` rejects without a message. */
  errorMessage?: string;
}

interface Props<T> {
  row: T;
  actions: RowAction<T>[];
  /** Actions shown as buttons; the rest go into a "More" menu. */
  maxInline?: number;
}

const text = <T,>(value: Text<T>, row: T) => (typeof value === 'function' ? value(row) : value);

/** Row buttons with permission checks, confirmation and toasts. Clicks never reach the row. */
export function RowActions<T>({ row, actions, maxInline = 2 }: Props<T>) {
  const permissions = useAuthStore((s) => s.permissionSet);
  const notify = useNotify();
  const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null);
  const [pending, setPending] = useState<RowAction<T> | null>(null);
  const [busy, setBusy] = useState(false);

  const visible = actions.filter((a) => !a.hidden?.(row) && (!a.permission || permissions.has(a.permission)));
  if (!visible.length) return null;

  const inline = visible.length > maxInline ? visible.slice(0, maxInline - 1) : visible;
  const overflow = visible.slice(inline.length);

  const run = async (action: RowAction<T>) => {
    setBusy(true);
    try {
      await action.onClick(row);
      if (action.successMessage) notify.success(text(action.successMessage, row));
    } catch (err) {
      notify.error(getErrorMessage(err, action.errorMessage));
    } finally {
      setBusy(false);
      setPending(null);
    }
  };

  const select = (action: RowAction<T>) => {
    setMenuAnchor(null);
    if (action.confirm) setPending(action);
    else void run(action);
  };

  const stop = (e: MouseEvent) => e.stopPropagation();

  return (
    <Box sx={{ display: 'flex', gap: 0.5, justifyContent: 'flex-end' }} onClick={stop}>
      {inline.map((a) => (
        <Button key={a.label} size="small" color={a.color ?? 'primary'} disabled={busy} onClick={() => select(a)}>
          {a.label}
        </Button>
      ))}
      {overflow.length > 0 && (
        <>
          <IconButton size="small" aria-label="More actions" disabled={busy} onClick={(e) => setMenuAnchor(e.currentTarget)}>
            <MoreVertIcon fontSize="small" />
          </IconButton>
          <Menu anchorEl={menuAnchor} open={Boolean(menuAnchor)} onClose={() => setMenuAnchor(null)} onClick={stop}>
            {overflow.map((a) => (
              <MenuItem key={a.label} onClick={() => select(a)} sx={a.color ? { color: `${a.color}.main` } : undefined}>
                {a.label}
              </MenuItem>
            ))}
          </Menu>
        </>
      )}
      {pending?.confirm && (
        <ConfirmDialog
          open
          title={pending.confirm.title}
          message={text(pending.confirm.message, row)}
          confirmLabel={pending.confirm.confirmLabel ?? pending.label}
          danger={pending.color === 'error'}
          loading={busy}
          onConfirm={() => void run(pending)}
          onCancel={() => setPending(null)}
        />
      )}
    </Box>
  );
}
