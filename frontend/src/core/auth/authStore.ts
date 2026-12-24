import { create } from 'zustand';
import { persist } from 'zustand/middleware';
import { queryClient } from '../api/queryClient';
import { setAccessToken } from './accessToken';

export interface OrganizationOption {
  id: number;
  name: string;
  isOwner: boolean;
}

export interface SessionUser {
  id: number;
  name: string;
  email: string;
  organizationId: number;
  organizationName: string;
  isOwner: boolean;
  isPlatformAdmin: boolean;
  permissions: string[];
  organizations: OrganizationOption[];
  /** This person must turn on two-step verification, for the organization or as a platform administrator: nothing else works until they do. */
  twoStepRequired?: boolean;
}

interface AuthState {
  user: SessionUser | null;
  isAuthenticated: boolean;
  /** From user.permissions. The server checks every call again; this only decides what to show. */
  permissionSet: Set<string>;
  setSession: (token: string, user: SessionUser) => void;
  setUser: (user: SessionUser) => void;
  clear: () => void;
}

export const useAuthStore = create<AuthState>()(
  persist(
    (set) => ({
      user: null,
      isAuthenticated: false,
      permissionSet: new Set<string>(),
      setSession: (token, user) => {
        setAccessToken(token);
        set({ user, isAuthenticated: true, permissionSet: new Set(user.permissions) });
      },
      setUser: (user) => set({ user, permissionSet: new Set(user.permissions) }),
      clear: () => {
        setAccessToken(null);
        set({ user: null, isAuthenticated: false, permissionSet: new Set() });
      },
    }),
    {
      name: 'qrmanager-auth',
      // The profile only: the access token stays in memory (accessToken.ts).
      partialize: ({ user, isAuthenticated }) => ({ user, isAuthenticated }),
      onRehydrateStorage: () => (state) => {
        if (state?.user) state.permissionSet = new Set(state.user.permissions);
      },
    },
  ),
);

const identity = (user: SessionUser | null) => (user ? `${user.id}:${user.organizationId}` : null);

/** Cached data belongs to one person in one organization: drop all of it when either changes. */
let lastIdentity = identity(useAuthStore.getState().user);
useAuthStore.subscribe((state) => {
  const next = identity(state.user);
  if (next === lastIdentity) return;
  lastIdentity = next;
  void queryClient.cancelQueries();
  queryClient.clear();
});
