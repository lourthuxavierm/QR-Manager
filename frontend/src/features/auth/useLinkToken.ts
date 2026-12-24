import { useSyncExternalStore } from 'react';

const subscribe = (onChange: () => void) => {
  window.addEventListener('hashchange', onChange);
  return () => window.removeEventListener('hashchange', onChange);
};

/** The token of an emailed link. It is in the URL fragment, which browsers never send to a server. Undefined before the page loads. */
export function useLinkToken(): string | null | undefined {
  return useSyncExternalStore(subscribe, () => new URLSearchParams(window.location.hash.slice(1)).get('token'), () => undefined);
}

/** Only a path on this site: "/x" but not "//evil.example", "/\evil.example" or one hidden behind a tab. */
export const safePath = (value: string | null) => (value && /^\/(?![/\\])\S*$/.test(value) ? value : '/');
