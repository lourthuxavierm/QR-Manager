/**
 * Keeps the tabs of one browser on one session. Every tab shares the refresh cookie, which the server rotates on each
 * refresh and treats a replayed token as theft. So refreshes run one at a time across tabs under a Web Lock, and tabs
 * tell each other about a new token, a different identity and a sign-out.
 */
const REFRESH_LOCK = 'qrmanager-auth-refresh';
const CHANNEL = 'qrmanager-auth';

export type SessionMessage =
  | { type: 'token'; token: string; userId: number; organizationId: number }
  | { type: 'identity'; userId: number; organizationId: number }
  | { type: 'logout' };

export function withRefreshLock<T>(work: () => Promise<T>): Promise<T> {
  const locks = typeof navigator !== 'undefined' ? navigator.locks : undefined;
  return locks ? (locks.request(REFRESH_LOCK, work) as Promise<T>) : work();
}

let channel: BroadcastChannel | null | undefined;

function getChannel(): BroadcastChannel | null {
  if (channel === undefined) channel = typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel(CHANNEL);
  return channel;
}

export function publishSession(message: SessionMessage): void {
  getChannel()?.postMessage(message);
}

/** Messages from other tabs; a tab never receives its own. Returns an unsubscribe function. */
export function subscribeSession(handler: (message: SessionMessage) => void): () => void {
  const target = getChannel();
  if (!target) return () => {};
  const listener = (event: MessageEvent<SessionMessage>) => handler(event.data);
  target.addEventListener('message', listener);
  return () => target.removeEventListener('message', listener);
}
