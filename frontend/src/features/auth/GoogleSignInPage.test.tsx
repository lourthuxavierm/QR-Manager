import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { StrictMode } from 'react';
import { api } from '../../core/api';
import { useAuthStore } from '../../core/auth';
import { GoogleSignInPage } from './pages/GoogleSignInPage';
import { safePath } from './useLinkToken';

const router = { replace: vi.fn() };
let search = '';
vi.mock('next/navigation', () => ({ useRouter: () => router, useSearchParams: () => new URLSearchParams(search) }));

const user = { id: 1, name: 'Asha', email: 'a@example.com', organizationId: 2, organizationName: 'Asha Stores', isOwner: true, isPlatformAdmin: false, permissions: [], organizations: [] };
const answer = (status: string, more = {}) => ({ status, next: '/campaigns', email: 'a@example.com', name: 'Asha', hasPassword: true, session: null, ...more });
const show = () => render(<StrictMode><QueryClientProvider client={new QueryClient()}><GoogleSignInPage /></QueryClientProvider></StrictMode>);

describe('GoogleSignInPage', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    router.replace.mockClear();
    useAuthStore.getState().clear();
    search = '';
  });

  it('asks the API once and starts the session', async () => {
    const post = vi.spyOn(api, 'post').mockResolvedValue(answer('signed_in', { session: { accessToken: 'token-1', user } }));
    show();
    await waitFor(() => expect(router.replace).toHaveBeenCalledWith('/campaigns'));
    expect(post).toHaveBeenCalledTimes(1);
    expect(useAuthStore.getState().user?.id).toBe(1);
  });

  it('asks for the password of an existing account and then for a code', async () => {
    const post = vi.spyOn(api, 'post').mockResolvedValueOnce(answer('password_required'));
    show();
    fireEvent.change(await screen.findByLabelText(/^password/i), { target: { value: 'secret-password' } });
    post.mockResolvedValueOnce(answer('two_step', { session: { accessToken: null, user: null, twoStep: { token: 'c-1', expiresAt: '' } } }));
    fireEvent.click(screen.getByRole('button', { name: 'Link and sign in' }));
    expect(await screen.findByRole('heading', { name: 'Two-step verification' })).toBeInTheDocument();
    expect(post).toHaveBeenLastCalledWith('/auth/google/complete', { password: 'secret-password' });
    expect(useAuthStore.getState().isAuthenticated).toBe(false);
  });

  it('explains a cancelled visit without asking the API', async () => {
    search = 'problem=cancelled';
    const post = vi.spyOn(api, 'post');
    show();
    expect(await screen.findByText(/You closed the Google sign-in/)).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();
  });
});

it('keeps the next page on this site', () => {
  for (const bad of ['//evil.example', '/\\evil.example', '/\t/evil.example', 'https://evil.example', null]) expect(safePath(bad)).toBe('/');
  expect(safePath('/campaigns/3?tab=codes')).toBe('/campaigns/3?tab=codes');
});
