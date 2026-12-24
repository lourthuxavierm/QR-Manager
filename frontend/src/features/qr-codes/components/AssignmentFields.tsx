import { Autocomplete, MenuItem, TextField } from '@mui/material';
import { useBranches } from '../../organization/api';
import { useTags } from '../api';

/** Branch picker. Hidden when the person can't read branches or there are none. */
export function BranchSelect({ value, onChange, label = 'Branch', emptyLabel = 'Whole organization' }: { value: number | null; onChange: (value: number | null) => void; label?: string; emptyLabel?: string }) {
  const { data } = useBranches();
  const branches = data?.filter((b) => b.status === 'active' || b.id === value) ?? [];
  if (!branches.length) return null;
  return (
    <TextField select label={label} value={value ?? ''} onChange={(e) => onChange(e.target.value === '' ? null : Number(e.target.value))} sx={{ minWidth: 180 }}
      slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
      <MenuItem value="">{emptyLabel}</MenuItem>
      {branches.map((b) => <MenuItem key={b.id} value={b.id}>{b.name}</MenuItem>)}
    </TextField>
  );
}

export function TagInput({ value, onChange }: { value: string[]; onChange: (value: string[]) => void }) {
  const { data } = useTags();
  return (
    <Autocomplete multiple freeSolo autoSelect size="small" options={data ?? []} value={value} onChange={(_, tags) => onChange([...new Set(tags.map((t) => t.trim().toLowerCase()).filter(Boolean))])}
      renderInput={(params) => <TextField {...params} label="Tags" helperText="Press Enter after each tag" />} />
  );
}
