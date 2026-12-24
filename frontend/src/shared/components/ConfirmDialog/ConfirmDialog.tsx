import CheckCircleOutlineIcon from '@mui/icons-material/CheckCircleOutlined';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutlined';
import WarningAmberIcon from '@mui/icons-material/WarningAmber';
import {
  Box, Button, Dialog, DialogActions, DialogContent,
  DialogContentText, DialogTitle,
} from '@mui/material';
import { useId } from 'react';
import type { ReactNode } from 'react';

export type ConfirmVariant = 'confirm' | 'delete' | 'warning';

interface Props {
  open: boolean;
  title: string;
  message: ReactNode;
  confirmLabel?: string;
  cancelLabel?: string;
  onConfirm: () => void;
  onCancel: () => void;
  loading?: boolean;
  /** Legacy flag: same as `variant="delete"` without the icon. */
  danger?: boolean;
  variant?: ConfirmVariant;
}

const VARIANT_ICON: Record<ConfirmVariant, ReactNode> = {
  confirm: null,
  delete: <DeleteOutlineIcon color="error" />,
  warning: <WarningAmberIcon color="warning" />,
};

export function ConfirmDialog({
  open, title, message, confirmLabel, cancelLabel = 'Cancel',
  onConfirm, onCancel, loading = false, danger = false, variant = 'confirm',
}: Props) {
  const titleId = useId();
  const color = variant === 'delete' || danger ? 'error' : variant === 'warning' ? 'warning' : 'primary';
  const icon = VARIANT_ICON[variant];
  return (
    <Dialog open={open} onClose={loading ? undefined : onCancel} maxWidth="xs" fullWidth aria-labelledby={titleId}>
      <DialogTitle id={titleId} sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
        {icon ? <Box component="span" aria-hidden="true" sx={{ display: 'flex' }}>{icon}</Box> : null}
        {title}
      </DialogTitle>
      <DialogContent>
        <DialogContentText component="div">{message}</DialogContentText>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onCancel} disabled={loading}>{cancelLabel}</Button>
        <Button onClick={onConfirm} variant="contained" color={color} disabled={loading}>
          {confirmLabel ?? (variant === 'delete' ? 'Delete' : variant === 'warning' ? 'Continue' : 'Confirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

type VariantProps = Omit<Props, 'variant' | 'danger'>;

/** Permanent removal; the confirm button is red and reads "Delete". */
export function DeleteDialog(props: VariantProps) {
  return <ConfirmDialog {...props} variant="delete" />;
}

/** An action with side effects the user should think about; the confirm button reads "Continue". */
export function WarningDialog(props: VariantProps) {
  return <ConfirmDialog {...props} variant="warning" />;
}

interface SuccessProps {
  open: boolean;
  title: string;
  message: ReactNode;
  onClose: () => void;
  closeLabel?: string;
  /** Optional follow-up, e.g. "View QR code". */
  action?: { label: string; onClick: () => void };
}

/** Confirms that something finished when a toast is not enough (e.g. a file was generated). */
export function SuccessDialog({ open, title, message, onClose, closeLabel = 'Close', action }: SuccessProps) {
  const titleId = useId();
  return (
    <Dialog open={open} onClose={onClose} maxWidth="xs" fullWidth aria-labelledby={titleId}>
      <DialogTitle id={titleId} sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
        <Box component="span" aria-hidden="true" sx={{ display: 'flex' }}><CheckCircleOutlineIcon color="success" /></Box>
        {title}
      </DialogTitle>
      <DialogContent>
        <DialogContentText component="div">{message}</DialogContentText>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} variant={action ? 'text' : 'contained'}>{closeLabel}</Button>
        {action ? <Button variant="contained" onClick={() => { onClose(); action.onClick(); }}>{action.label}</Button> : null}
      </DialogActions>
    </Dialog>
  );
}
