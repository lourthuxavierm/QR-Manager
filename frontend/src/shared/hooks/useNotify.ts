import { useMemo } from 'react';
import { useShellNotificationsStore } from '../../layouts/AppShell/shellNotificationsStore';
import type { ShellNotificationSeverity } from '../../layouts/AppShell/shellNotificationsStore';

export interface NotifyApi {
  show: (message: string, severity?: ShellNotificationSeverity) => void;
  success: (message: string) => void;
  error: (message: string) => void;
  info: (message: string) => void;
  warning: (message: string) => void;
}

/** Raises toasts through the shell notification queue rendered by `NotificationCenter`. */
export function useNotify(): NotifyApi {
  const enqueue = useShellNotificationsStore((s) => s.enqueue);
  return useMemo(() => {
    const show = (message: string, severity: ShellNotificationSeverity = 'success') => {
      enqueue({ message, severity });
    };
    return {
      show,
      success: (m) => show(m, 'success'),
      error: (m) => show(m, 'error'),
      info: (m) => show(m, 'info'),
      warning: (m) => show(m, 'warning'),
    };
  }, [enqueue]);
}
