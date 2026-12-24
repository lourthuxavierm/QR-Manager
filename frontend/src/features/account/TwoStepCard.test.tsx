import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import { api } from '../../core/api';
import { TwoStepCard } from './components/TwoStepCard';

const setup = { key: 'JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP', uri: 'otpauth://totp/Antony%20QR%20Manager:a%40example.com?secret=JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP&issuer=Antony%20QR%20Manager', expiresAt: '' };

it('turns two-step verification on and shows the recovery codes once', async () => {
  vi.spyOn(api, 'get').mockResolvedValue({ enabled: false, recoveryCodesLeft: 0, hasPassword: true, requiredBy: null });
  const post = vi.spyOn(api, 'post').mockResolvedValueOnce(setup).mockResolvedValueOnce({ recoveryCodes: ['aaaa-bbbb-cccc-dddd'] });
  render(<QueryClientProvider client={new QueryClient()}><TwoStepCard /></QueryClientProvider>);

  fireEvent.click(await screen.findByRole('button', { name: 'Turn on' }));
  fireEvent.change(screen.getByLabelText(/^password/i), { target: { value: 'secret-password' } });
  fireEvent.click(screen.getByRole('button', { name: 'Continue' }));
  // Drawn here, not by a server.
  expect(await screen.findByAltText('QR code for your authenticator app')).toHaveAttribute('src', expect.stringMatching(/^data:image\/svg/));
  expect(screen.getByText('JBSW Y3DP EHPK 3PXP JBSW Y3DP EHPK 3PXP')).toBeInTheDocument();

  fireEvent.change(screen.getByLabelText(/^code/i), { target: { value: '123456' } });
  fireEvent.click(screen.getByRole('button', { name: 'Confirm' }));
  expect(await screen.findByText('aaaa-bbbb-cccc-dddd')).toBeInTheDocument();
  expect(post).toHaveBeenLastCalledWith('/auth/two-step/confirm', { code: '123456' });
});
