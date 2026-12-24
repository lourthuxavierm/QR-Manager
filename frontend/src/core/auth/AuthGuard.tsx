'use client';

import { usePathname, useRouter } from 'next/navigation';
import { useEffect, useSyncExternalStore } from 'react';
import type { ReactNode } from 'react';
import { LoadingSpinner } from '../../shared/components/LoadingSpinner/LoadingSpinner';
import { api } from '../api/client';
import { useAuthStore } from './authStore';
import type { SessionUser } from './authStore';
import { followOtherTabs } from './session';

/**
 * Shows signed-in screens only in the browser: the access token lives in memory, so the server never knows who the
 * user is. After a reload the first API call gets 401 and the client refreshes silently from the HttpOnly cookie.
 */
export function AuthGuard({ children }: { children: ReactNode }) {
  const router = useRouter();
  const pathname = usePathname();
  const isAuthenticated = useAuthStore((s) => s.isAuthenticated);
  const hydrated = useSyncExternalStore(
    (onChange) => useAuthStore.persist.onFinishHydration(onChange),
    () => useAuthStore.persist.hasHydrated(),
    () => false,
  );

  useEffect(() => followOtherTabs(), []);

  // The stored profile may be old: roles and organizations are read again on every visit.
  useEffect(() => {
    if (hydrated && isAuthenticated) api.get<SessionUser>('/auth/me').then(useAuthStore.getState().setUser, () => {});
  }, [hydrated, isAuthenticated]);

  useEffect(() => {
    if (hydrated && !isAuthenticated) router.replace(pathname === '/' ? '/login' : `/login?next=${encodeURIComponent(pathname)}`);
  }, [hydrated, isAuthenticated, router, pathname]);

  return hydrated && isAuthenticated ? children : <LoadingSpinner fullPage />;
}
