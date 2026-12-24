'use client';

import { Alert, Box, Button, FormHelperText, Paper, TextField, Typography } from '@mui/material';
import { useState } from 'react';
import type { ChangeEvent } from 'react';
import { ConfirmDialog } from '../../../shared/components/ConfirmDialog/ConfirmDialog';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { useSave } from '../../../shared/hooks/useSave';
import { Color } from '../../qr-codes/components/DesignEditor';
import { brandingApi } from '../api';
import type { Brand, Branding } from '../api';
import { LOGO_TYPES, MAX_LOGO_BYTES, accentProblem } from '../rules';
import { PlanInfo } from './PlanInfo';
import { PublicPagePreview } from './PublicPagePreview';

export function BrandForm({ branding }: { branding: Branding }) {
  const [brand, setBrand] = useState<Brand>(branding.brand ?? { name: '', logo: null, accentColor: '#1F5FD0', supportUrl: null });
  const [logoError, setLogoError] = useState('');
  const [removing, setRemoving] = useState(false);
  const save = useSave({ save: () => brandingApi.save(brand), refresh: ['branding'], success: 'Branding saved.' });
  const reset = useSave({ save: brandingApi.reset, refresh: ['branding'], success: 'Branding removed.' });
  const set = (change: Partial<Brand>) => setBrand((current) => ({ ...current, ...change }));
  const problem = accentProblem(brand.accentColor);

  const pickLogo = (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (!file) return;
    if (!LOGO_TYPES.includes(file.type) || file.size > MAX_LOGO_BYTES) {
      setLogoError('Choose a PNG, JPEG or WebP image of 150 KB or less.');
      return;
    }
    const reader = new FileReader();
    reader.onload = () => { setLogoError(''); set({ logo: String(reader.result) }); };
    reader.onerror = () => setLogoError('The image could not be read. Try another file.');
    reader.readAsDataURL(file);
  };

  return (
    <>
      {branding.included ? null : <PlanInfo>{branding.brand ? 'Your plan doesn’t include your own branding any more, so people see the standard look. Your settings are kept.' : 'Your own branding isn’t included in your plan.'}</PlanInfo>}
      <Box sx={{ display: 'grid', gap: 3, gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: 'minmax(0, 1fr) 380px' }, alignItems: 'start' }}>
        <Paper variant="outlined" component="form" onSubmit={(e) => { e.preventDefault(); save.mutate(); }} sx={{ p: { xs: 2, md: 3 }, borderRadius: 2 }}>
          <ErrorNotice error={save.error} />
          <Box component="fieldset" disabled={!branding.included} sx={{ display: 'grid', gap: 2.5, border: 0, m: 0, p: 0, minWidth: 0 }}>
            <TextField label="Brand name" required disabled={!branding.included} value={brand.name} onChange={(e) => set({ name: e.target.value })} helperText="The name of your own business" slotProps={{ htmlInput: { maxLength: 80 } }} />
            <Box>
              <Typography variant="body2" sx={{ mb: 0.75, fontWeight: 500 }}>Logo</Typography>
              <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', flexWrap: 'wrap' }}>
                <Button component="label" variant="outlined" size="small" disabled={!branding.included}>
                  {brand.logo ? 'Change logo' : 'Add logo'}
                  <Box component="input" type="file" accept={LOGO_TYPES.join(',')} onChange={pickLogo} sx={{ position: 'absolute', width: 1, height: 1, opacity: 0 }} />
                </Button>
                {brand.logo ? <Button size="small" color="inherit" disabled={!branding.included} onClick={() => set({ logo: null })}>Remove</Button> : null}
              </Box>
              <FormHelperText error={!!logoError}>{logoError || 'PNG, JPEG or WebP, up to 150 KB. It is shown on white.'}</FormHelperText>
            </Box>
            <Box>
              <Color label="Accent colour" value={brand.accentColor} onChange={(accentColor) => set({ accentColor })} />
              {problem ? <Alert severity="warning" sx={{ mt: 1 }}>{problem}</Alert> : <FormHelperText>For buttons and links</FormHelperText>}
            </Box>
            <TextField label="Support link (optional)" type="url" disabled={!branding.included} placeholder="https://yourshop.com/contact" value={brand.supportUrl ?? ''} onChange={(e) => set({ supportUrl: e.target.value || null })} helperText="Where people can reach you. It must start with https://" />
          </Box>
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap', mt: 2.5 }}>
            <Button type="submit" variant="contained" disabled={!branding.included || !!problem || save.isPending}>Save branding</Button>
            {branding.brand ? <Button color="error" type="button" onClick={() => setRemoving(true)}>Remove branding</Button> : null}
          </Box>
        </Paper>
        <Box>
          <PublicPagePreview brand={brand} />
          <Typography variant="body2" color="textSecondary" sx={{ mt: 1.5 }}>
            Shown when a dynamic code doesn’t open its link, and in the sidebar for your team. “Report a problem” always stays. Pages that ask for a password also say that QR Manager provides them, and blocked pages never show a brand.
          </Typography>
        </Box>
      </Box>
      {removing ? <ConfirmDialog open danger title="Remove your branding?" message={<><ErrorNotice error={reset.error} />People see the standard look again. Your logo and settings are deleted.</>} confirmLabel="Remove" loading={reset.isPending}
        onConfirm={() => reset.mutate(undefined, { onSuccess: () => setRemoving(false) })} onCancel={() => { setRemoving(false); reset.reset(); }} /> : null}
    </>
  );
}
