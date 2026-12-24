import { create } from 'zustand';

export type ShellNotificationSeverity = 'success' | 'error' | 'warning' | 'info';

export interface ShellNotificationItem {
  id: string;
  message: string;
  severity: ShellNotificationSeverity;
  autoHideDuration?: number;
}

interface ShellNotificationsState {
  queue: ShellNotificationItem[];
  enqueue: (notification: Omit<ShellNotificationItem, 'id'> & { id?: string }) => string;
  dismiss: (id: string) => void;
  clear: () => void;
}

export const useShellNotificationsStore = create<ShellNotificationsState>((set) => ({
  queue: [],
  enqueue: (notification) => {
    const id = notification.id ?? `${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;
    set((state) => ({
      queue: [...state.queue, { ...notification, id }],
    }));
    return id;
  },
  dismiss: (id) => set((state) => ({
    queue: state.queue.filter((item) => item.id !== id),
  })),
  clear: () => set({ queue: [] }),
}));