import { Alert, Box, Button, Typography } from '@mui/material';
import { saveBlob } from '../../../core/api';
import { useNotify } from '../../../shared/hooks/useNotify';

/** The only time these codes are visible. */
export function RecoveryCodeList({ codes, onDone }: { codes: string[]; onDone: () => void }) {
  const notify = useNotify();
  const text = codes.join('\n');
  const copy = () => navigator.clipboard.writeText(text).then(() => notify.success('Recovery codes copied.'), () => notify.error('Copying didn’t work. Select the codes and copy them.'));
  return (
    <>
      <Alert severity="warning">Save these recovery codes now. We can’t show them again. Each works once when you don’t have your phone.</Alert>
      <Box component="ul" aria-label="Recovery codes" sx={{ m: 0, p: 2, listStyle: 'none', display: 'grid', gridTemplateColumns: { xs: '1fr', sm: '1fr 1fr' }, gap: 1, bgcolor: 'action.hover', borderRadius: 1 }}>
        {codes.map((code) => <Typography component="li" key={code} sx={{ fontFamily: 'monospace' }}>{code}</Typography>)}
      </Box>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1 }}>
        <Button variant="outlined" onClick={() => void copy()}>Copy</Button>
        <Button variant="outlined" onClick={() => saveBlob(new Blob([`Antony QR Manager recovery codes\nEach code works once.\n\n${text}\n`], { type: 'text/plain' }), 'qr-manager-recovery-codes.txt')}>Download</Button>
        <Button variant="contained" onClick={onDone}>I saved the codes</Button>
      </Box>
    </>
  );
}
