import { create } from 'zustand';

interface SessionState {
  /** Set when the refresh token is missing or rejected while the user is signed in. */
  expired: boolean;
  markExpired: () => void;
  reset: () => void;
}

export const useSessionStore = create<SessionState>((set) => ({
  expired: false,
  markExpired: () => set({ expired: true }),
  reset: () => set({ expired: false }),
}));
