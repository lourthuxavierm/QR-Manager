import { create } from 'zustand';

interface ShellNetworkState {
  isOnline: boolean;
  apiReachable: boolean;
  lastApiErrorAt: number | null;
  lastApiSuccessAt: number | null;
  setOnlineStatus: (isOnline: boolean) => void;
  markApiSuccess: () => void;
  markApiFailure: () => void;
}

export const useShellNetworkStore = create<ShellNetworkState>((set) => ({
  isOnline: typeof navigator === 'undefined' ? true : navigator.onLine,
  apiReachable: true,
  lastApiErrorAt: null,
  lastApiSuccessAt: null,
  setOnlineStatus: (isOnline) => set((state) => ({
    isOnline,
    apiReachable: isOnline ? state.apiReachable : false,
  })),
  markApiSuccess: () => set({ apiReachable: true, lastApiSuccessAt: Date.now() }),
  markApiFailure: () => set({ apiReachable: false, lastApiErrorAt: Date.now() }),
}));