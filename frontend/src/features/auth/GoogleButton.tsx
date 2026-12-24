import { Alert, Box, ButtonBase, Divider } from '@mui/material';
import { useMutation, useQuery } from '@tanstack/react-query';
import { api, getErrorMessage } from '../../core/api';

/** Leaves the site for the address the API built. */
export function goToProvider({ url }: { url: string }) {
  if (url.startsWith('https://')) window.location.assign(url);
}

export const useGoogleAvailable = () => useQuery({ queryKey: ['sign-in-providers'], queryFn: () => api.get<{ google: boolean }>('/auth/providers'), staleTime: Infinity }).data?.google ?? false;

interface Props {
  label: string;
  next?: string;
  invitationToken?: string;
}

/** Colours and logo follow Google's branding rules in both colour modes. Nothing is shown while Google sign-in is not set up. */
export function GoogleButton({ label, next, invitationToken }: Props) {
  const available = useGoogleAvailable();
  const start = useMutation({ mutationFn: () => api.post<{ url: string }>('/auth/google/start', { next, invitationToken }), onSuccess: goToProvider });
  if (!available) return null;
  return (
    <Box sx={{ display: 'grid', gap: 2, mb: 2, mt: 1 }}>
      <Divider>or</Divider>
      {start.error ? <Alert severity="error">{getErrorMessage(start.error)}</Alert> : null}
      <ButtonBase type="button" disabled={start.isPending} onClick={() => start.mutate()}
        sx={{ minHeight: 42, gap: '10px', px: '12px', borderRadius: 1, border: '1px solid #747775', bgcolor: '#fff', color: '#1F1F1F', fontSize: '0.875rem', fontWeight: 500, '&:hover': { bgcolor: '#F7F8F8' }, '&.Mui-focusVisible': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: 2 } }}>
        <GoogleLogo />{label}
      </ButtonBase>
    </Box>
  );
}

function GoogleLogo() {
  return (
    <svg width="18" height="18" viewBox="0 0 48 48" aria-hidden="true">
      <path fill="#EA4335" d="M24 9.5c3.54 0 6.71 1.22 9.21 3.6l6.85-6.85C35.9 2.38 30.47 0 24 0 14.62 0 6.51 5.38 2.56 13.22l7.98 6.19C12.43 13.72 17.74 9.5 24 9.5z" />
      <path fill="#4285F4" d="M46.98 24.55c0-1.57-.15-3.09-.38-4.55H24v9.02h12.94c-.58 2.96-2.26 5.48-4.78 7.18l7.73 6c4.51-4.18 7.09-10.36 7.09-17.65z" />
      <path fill="#FBBC05" d="M10.53 28.59c-.48-1.45-.76-2.99-.76-4.59s.27-3.14.76-4.59l-7.98-6.19C.92 16.46 0 20.12 0 24c0 3.88.92 7.54 2.56 10.78l7.97-6.19z" />
      <path fill="#34A853" d="M24 48c6.48 0 11.93-2.13 15.89-5.81l-7.73-6c-2.15 1.45-4.92 2.3-8.16 2.3-6.26 0-11.57-4.22-13.47-9.91l-7.98 6.19C6.51 42.62 14.62 48 24 48z" />
    </svg>
  );
}
