/**
 * The access token lives in memory only: page scripts injected through XSS cannot lift it from storage, and it is
 * gone when the tab closes. The refresh token is an HttpOnly cookie the browser sends to /api/v1 and JavaScript
 * cannot read, so after a reload the first API call gets 401 and the client refreshes silently from that cookie.
 */
let accessToken: string | null = null;

export function getAccessToken(): string | null {
  return accessToken;
}

export function setAccessToken(token: string | null): void {
  accessToken = token || null;
}

/** Earlier versions kept tokens in web storage; remove them so nothing readable is left behind. */
export function removeLegacyStoredTokens(): void {
  try {
    localStorage.removeItem('auth_token');
    sessionStorage.removeItem('refreshToken');
  } catch {
    // Storage blocked: nothing to clean up.
  }
}

removeLegacyStoredTokens();
