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
