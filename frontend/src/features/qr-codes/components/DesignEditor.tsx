import { Alert, Box, Button, FormHelperText, TextField, ToggleButton, ToggleButtonGroup, Typography } from '@mui/material';
import { useId, useState } from 'react';
import type { ChangeEvent } from 'react';
import { designProblem } from '../qrRenderer';
import type { QrDesign } from '../types';

const MAX_LOGO_BYTES = 150 * 1024;

function Choice<T extends string>({ label, value, options, onChange }: { label: string; value: T; options: { value: T; label: string }[]; onChange: (value: T) => void }) {
  return (
    <Box>
      <Typography variant="body2" sx={{ mb: 0.75, fontWeight: 500 }}>{label}</Typography>
      <ToggleButtonGroup exclusive fullWidth size="small" aria-label={label} value={value} onChange={(_, v: T | null) => v && onChange(v)}>
        {options.map((o) => <ToggleButton key={o.value} value={o.value} sx={{ textTransform: 'none' }}>{o.label}</ToggleButton>)}
      </ToggleButtonGroup>
    </Box>
  );
}

export function Color({ label, value, onChange }: { label: string; value: string; onChange: (value: string) => void }) {
  const id = useId();
  return (
    <Box>
      <Typography component="label" htmlFor={id} variant="body2" sx={{ display: 'block', mb: 0.75, fontWeight: 500 }}>{label}</Typography>
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
        <Box component="input" type="color" id={id} value={value.toLowerCase()} onChange={(e: ChangeEvent<HTMLInputElement>) => onChange(e.target.value.toUpperCase())}
          sx={{ width: 44, height: 36, p: 0.25, border: '1px solid', borderColor: 'divider', borderRadius: 1, bgcolor: 'background.paper', cursor: 'pointer' }} />
        <Typography variant="body2" color="textSecondary">{value}</Typography>
      </Box>
    </Box>
  );
}

export function DesignEditor({ design, onChange }: { design: QrDesign; onChange: (design: QrDesign) => void }) {
  const [logoError, setLogoError] = useState('');
  const set = (change: Partial<QrDesign>) => onChange({ ...design, ...change });
  const problem = designProblem(design);

  const pickLogo = async (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (!file) return;
    if (!['image/png', 'image/jpeg'].includes(file.type) || file.size > MAX_LOGO_BYTES) {
      setLogoError('Choose a PNG or JPEG image of 150 KB or less.');
      return;
    }
    const reader = new FileReader();
    reader.onload = () => { setLogoError(''); set({ logo: String(reader.result) }); };
    reader.onerror = () => setLogoError('The image could not be read. Try another file.');
    reader.readAsDataURL(file);
  };

  return (
    <Box sx={{ display: 'grid', gap: 2.5 }}>
      <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: '1fr 1fr', sm: 'repeat(3, 1fr)' } }}>
        <Color label="Code" value={design.foregroundColor} onChange={(foregroundColor) => set({ foregroundColor })} />
        <Color label="Background" value={design.backgroundColor} onChange={(backgroundColor) => set({ backgroundColor })} />
        <Color label="Corners" value={design.eyeColor || design.foregroundColor} onChange={(eyeColor) => set({ eyeColor })} />
      </Box>
      {problem ? <Alert severity="warning">{problem}</Alert> : null}
      <Choice label="Pattern" value={design.modulePattern} onChange={(modulePattern) => set({ modulePattern })}
        options={[{ value: 'square', label: 'Square' }, { value: 'rounded', label: 'Rounded' }, { value: 'dots', label: 'Dots' }]} />
      <Box>
        <Choice label="Corner style" value={design.eyePattern} onChange={(eyePattern) => set({ eyePattern })}
          options={[{ value: 'square', label: 'Square' }, { value: 'rounded', label: 'Rounded' }, { value: 'circle', label: 'Circle' }]} />
        <FormHelperText>Square corners work with the widest range of scanner apps.</FormHelperText>
      </Box>
      <TextField label="Text under the code" placeholder="Scan for menu" value={design.frameText ?? ''} onChange={(e) => set({ frameText: e.target.value || null })} slotProps={{ htmlInput: { maxLength: 30 } }} />
      <Box>
        <Typography variant="body2" sx={{ mb: 0.75, fontWeight: 500 }}>Logo</Typography>
        <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', flexWrap: 'wrap' }}>
          <Button component="label" variant="outlined" size="small">
            {design.logo ? 'Change logo' : 'Add logo'}
            <Box component="input" type="file" accept="image/png,image/jpeg" onChange={pickLogo} sx={{ position: 'absolute', width: 1, height: 1, opacity: 0 }} />
          </Button>
          {design.logo ? <Button size="small" color="inherit" onClick={() => set({ logo: null })}>Remove</Button> : null}
        </Box>
        <FormHelperText error={!!logoError}>{logoError || 'PNG or JPEG, up to 150 KB. A square image looks best.'}</FormHelperText>
      </Box>
    </Box>
  );
}
