import axios from 'axios';
import type { AxiosError, AxiosResponse, InternalAxiosRequestConfig } from 'axios';
import { useShellNetworkStore } from '../../layouts/AppShell/shellNetworkStore';
import { getAccessToken, setAccessToken } from '../auth/accessToken';
import { useAuthStore } from '../auth/authStore';
import type { SessionUser } from '../auth/authStore';
import { useSessionStore } from '../auth/sessionStore';
import { publishSession, withRefreshLock } from '../auth/sessionSync';
import { ENV } from '../config/env';
import type { ApiResponse } from '../types';
import { ApiRequestError } from './errors';

export interface SessionResponse {
  accessToken: string;
  user: SessionUser;
}

/** Answer to a first sign-in step: a session, or a challenge that needs a code. */
export interface SignInResponse {
  accessToken: string | null;
  user: SessionUser | null;
  twoStep?: { token: string; expiresAt: string } | null;
}

export const apiClient = axios.create({
  baseURL: ENV.API_BASE_URL,
  // The refresh token is an HttpOnly cookie. The custom header asks the server to keep it out of response bodies and
  // makes a cross-site request preflight, so another site can't use the cookie.
  withCredentials: true,
  headers: { 'Content-Type': 'application/json', 'X-Session-Transport': 'cookie' },
  timeout: 60_000,
});

/** A 401 from these means "wrong credentials" or "no session", not "access token expired". */
const NO_REFRESH = ['/auth/refresh', '/auth/logout', '/auth/login', '/auth/signup', '/auth/invitations', '/auth/providers', '/auth/google/start', '/auth/google/complete'];

const isSessionCall = (url?: string) => NO_REFRESH.some((path) => url?.startsWith(path));

apiClient.interceptors.request.use(async (config) => {
  let token = getAccessToken();
  // After a reload the token is gone but the cookie is not: refresh first instead of sending a call that must fail.
  if (!token && useAuthStore.getState().isAuthenticated && !isSessionCall(config.url)) token = await refreshOrExpire();
  if (token) config.headers.Authorization = `Bearer ${token}`;
  return config;
});

let inFlight: Promise<string> | null = null;

/** One refresh at a time in this tab, and across tabs under the lock. */
function refreshAccessToken(): Promise<string> {
  inFlight ??= runRefresh().finally(() => {
    inFlight = null;
  });
  return inFlight;
}

async function runRefresh(): Promise<string> {
  const startedWith = getAccessToken();
  return withRefreshLock(async () => {
    const current = getAccessToken();
    if (current && current !== startedWith) return current;
    const { accessToken, user } = unwrap(await apiClient.post<ApiResponse<SessionResponse>>('/auth/refresh', {}));
    useAuthStore.getState().setSession(accessToken, user);
    publishSession({ type: 'token', token: accessToken, userId: user.id, organizationId: user.organizationId });
    return accessToken;
  });
}

/** Offline is not signed out: only a refused refresh ends the session. */
async function refreshOrExpire(): Promise<string> {
  try {
    return await refreshAccessToken();
  } catch (error) {
    if (error instanceof ApiRequestError && error.status === 401) {
      setAccessToken(null);
      useSessionStore.getState().markExpired();
    }
    throw error;
  }
}

apiClient.interceptors.response.use(
  (response) => {
    useShellNetworkStore.getState().markApiSuccess();
    return response;
  },
  async (error: AxiosError<ApiResponse<unknown>>) => {
    // A refresh that failed in the request interceptor is already explained.
    if (error instanceof ApiRequestError) throw error;
    const original = error.config as (InternalAxiosRequestConfig & { _retry?: boolean }) | undefined;
    const status = error.response?.status;
    if (!axios.isCancel(error)) {
      // Any HTTP answer proves the API is reachable; only no answer or a gateway error is an outage.
      if (status === undefined || (status >= 502 && status <= 504)) useShellNetworkStore.getState().markApiFailure();
      else useShellNetworkStore.getState().markApiSuccess();
    }

    if (status === 401 && original && !original._retry && !isSessionCall(original.url)) {
      original._retry = true;
      original.headers.Authorization = `Bearer ${await refreshOrExpire()}`;
      return apiClient(original);
    }

    const body = await readBody(error.response?.data);
    // The owner turned the requirement on while this tab was open: show the setup screen.
    const { user, setUser } = useAuthStore.getState();
    if (user && !user.twoStepRequired && body?.errors?.[0] === 'TWO_STEP_REQUIRED') setUser({ ...user, twoStepRequired: true, permissions: [] });
    const fallback = status === undefined ? 'The server can’t be reached. Check your connection and try again.' : 'Something went wrong. Try again.';
    throw new ApiRequestError(body?.message || fallback, status, body);
  },
);

/** A failed file download carries its JSON error as a Blob. */
async function readBody(data: unknown): Promise<ApiResponse<unknown> | undefined> {
  if (!(data instanceof Blob)) return data as ApiResponse<unknown> | undefined;
  try {
    return JSON.parse(await data.text()) as ApiResponse<unknown>;
  } catch {
    return undefined;
  }
}

export function unwrap<T>(response: AxiosResponse<ApiResponse<T>>): T {
  return response.data.data;
}

export const api = {
  get: <T>(url: string, params?: object) => apiClient.get<ApiResponse<T>>(url, { params }).then(unwrap),
  post: <T = null>(url: string, body: object = {}) => apiClient.post<ApiResponse<T>>(url, body).then(unwrap),
  put: <T = null>(url: string, body: object = {}) => apiClient.put<ApiResponse<T>>(url, body).then(unwrap),
  delete: <T = null>(url: string) => apiClient.delete<ApiResponse<T>>(url).then(unwrap),
  /** Downloads a file with the server's file name. */
  download: async (url: string, params?: object) => {
    const response = await apiClient.get<Blob>(url, { params, responseType: 'blob' });
    const header = String(response.headers['content-disposition'] ?? '');
    const encoded = /filename\*=UTF-8''([^;]+)/i.exec(header)?.[1];
    saveBlob(response.data, encoded ? decodeURIComponent(encoded) : /filename="?([^";]+)"?/i.exec(header)?.[1] ?? 'download');
  },
};

export function saveBlob(blob: Blob, fileName: string) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
}
