import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { api } from '../../core/api';
import { ApiRequestError } from '../../core/api/errors';
import { getAccessToken } from '../../core/auth/accessToken';
import { useAuthStore } from '../../core/auth';
import { LoginPage } from './pages/AuthPages';

const replace = vi.fn();
vi.mock('next/navigation', () => ({ useRouter: () => ({ replace }), useSearchParams: () => new URLSearchParams('next=/campaigns/3') }));

const user = { id: 1, name: 'Asha', email: 'a@example.com', organizationId: 2, organizationName: 'Asha Stores', isOwner: true, isPlatformAdmin: false, permissions: ['qr.view'], organizations: [] };

function signIn() {
  render(<QueryClientProvider client={new QueryClient()}><LoginPage /></QueryClientProvider>);
  fireEvent.change(screen.getByLabelText(/email/i), { target: { value: 'a@example.com' } });
  fireEvent.change(screen.getByLabelText(/^password/i), { target: { value: 'secret-password' } });
  fireEvent.click(screen.getByRole('button', { name: 'Sign in' }));
}

describe('LoginPage', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    replace.mockClear();
    useAuthStore.getState().clear();
    vi.spyOn(api, 'get').mockResolvedValue({ google: false });
  });

  it('asks for a code before it starts a session, and accepts a recovery code', async () => {
    const post = vi.spyOn(api, 'post').mockResolvedValueOnce({ accessToken: null, user: null, twoStep: { token: 'challenge-1', expiresAt: '' } });
    signIn();
    expect(await screen.findByRole('heading', { name: 'Two-step verification' })).toBeInTheDocument();
    expect(useAuthStore.getState().isAuthenticated).toBe(false);
    expect(JSON.stringify({ ...localStorage })).not.toContain('challenge-1');

    post.mockRejectedValueOnce(new ApiRequestError('The code is wrong.', 401));
    fireEvent.change(screen.getByLabelText(/^code/i), { target: { value: '000000' } });
    fireEvent.click(screen.getByRole('button', { name: 'Verify' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('The code is wrong.');

    fireEvent.click(screen.getByRole('button', { name: /recovery code/i }));
    fireEvent.change(screen.getByLabelText(/recovery code/i), { target: { value: 'abcd-efgh' } });
    post.mockResolvedValueOnce({ accessToken: 'token-9', user });
    fireEvent.click(screen.getByRole('button', { name: 'Verify' }));
    await waitFor(() => expect(replace).toHaveBeenCalledWith('/campaigns/3'));
    expect(post).toHaveBeenLastCalledWith('/auth/login/two-step', { token: 'challenge-1', code: 'abcd-efgh' });
  });

  it('shows the Google button only when Google sign-in is set up', async () => {
    vi.spyOn(api, 'get').mockResolvedValue({ google: true });
    render(<QueryClientProvider client={new QueryClient()}><LoginPage /></QueryClientProvider>);
    expect(await screen.findByRole('button', { name: 'Sign in with Google' })).toBeInTheDocument();
  });

  it('returns to the requested page and keeps the token out of storage', async () => {
    vi.spyOn(api, 'post').mockResolvedValue({ accessToken: 'token-123', user });
    signIn();
    await waitFor(() => expect(replace).toHaveBeenCalledWith('/campaigns/3'));
    expect(getAccessToken()).toBe('token-123');
    expect(useAuthStore.getState().permissionSet.has('qr.view')).toBe(true);
    expect(JSON.stringify({ ...localStorage })).not.toContain('token-123');
  });

  it('shows why sign-in failed', async () => {
    vi.spyOn(api, 'post').mockRejectedValue(new ApiRequestError('The email or password is wrong.', 401));
    signIn();
    expect(await screen.findByRole('alert')).toHaveTextContent('The email or password is wrong.');
  });
});
