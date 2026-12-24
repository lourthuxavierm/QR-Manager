import { api } from '../api/client';
import type { SessionResponse } from '../api/client';
import { setAccessToken } from './accessToken';
import { useAuthStore } from './authStore';
import { publishSession, subscribeSession } from './sessionSync';

/** After sign-in, sign-up, an accepted invitation or an organization switch. */
export function startSession({ accessToken, user }: SessionResponse): void {
  useAuthStore.getState().setSession(accessToken, user);
  publishSession({ type: 'identity', userId: user.id, organizationId: user.organizationId });
}

/** Ends the session on the server, in this tab and in the other tabs. Local data is cleared even when offline. */
export async function signOut(): Promise<void> {
  try {
    await api.post('/auth/logout');
  } catch {
    // Already signed out or offline.
  }
  useAuthStore.getState().clear();
  publishSession({ type: 'logout' });
}

/** Follows the other tabs. Returns an unsubscribe function. */
export function followOtherTabs(): () => void {
  return subscribeSession((message) => {
    const { user, clear } = useAuthStore.getState();
    if (message.type === 'logout') {
      clear();
      return;
    }
    // The shared cookie now belongs to another person or organization: load that session cleanly instead of mixing two.
    if (!user || user.id !== message.userId || user.organizationId !== message.organizationId) {
      setAccessToken(null);
      window.location.assign('/');
      return;
    }
    if (message.type === 'token') setAccessToken(message.token);
  });
}
