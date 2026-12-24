import { Alert, Autocomplete, Box, Button, MenuItem, Paper, TextField, Typography } from '@mui/material';
import { useState } from 'react';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import type { ConditionType, RuleCondition, VisitorRule } from './api';
import { CONDITION_LABELS, CONDITION_TYPES, MAX_CONDITIONS, newCondition, optionsFor, ruleProblem, valueLabel } from './conditions';

interface Props { rule: VisitorRule | null; timezone: string; countryAvailable: boolean; error: unknown; saving: boolean; onSave: (rule: VisitorRule) => void; onClose: () => void }

export function RuleDrawer({ rule, timezone, countryAvailable, error, saving, onSave, onClose }: Props) {
  const [name, setName] = useState(rule?.name ?? '');
  const [url, setUrl] = useState(rule?.url ?? '');
  const [conditions, setConditions] = useState<RuleCondition[]>(rule?.conditions ?? [newCondition('device')]);
  const [problem, setProblem] = useState<string | null>(null);
  const free = CONDITION_TYPES.filter((t) => !conditions.some((c) => c.type === t) && (t !== 'country' || countryAvailable));
  const change = (index: number, next: RuleCondition) => setConditions(conditions.map((c, i) => (i === index ? next : c)));
  const submit = () => {
    const found = ruleProblem(conditions);
    setProblem(found);
    if (!found) onSave({ id: rule?.id ?? null, name, url, enabled: rule?.enabled ?? true, conditions });
  };

  return (
    <FormDrawer open title={rule ? 'Edit rule' : 'Add rule'} onClose={onClose} onSubmit={submit} isLoading={saving}>
      <ErrorNotice error={error} />
      {problem ? <Alert severity="error" sx={{ mb: 2 }}>{problem}</Alert> : null}
      <Box sx={{ display: 'grid', gap: 2, pt: 1 }}>
        <TextField label="Name" required value={name} onChange={(e) => setName(e.target.value)} helperText="Only your team sees it" slotProps={{ htmlInput: { maxLength: 160 } }} />
        <TextField label="Opens this link" required value={url} onChange={(e) => setUrl(e.target.value)} slotProps={{ htmlInput: { maxLength: 2048 } }} />
        <Typography variant="h6" component="h3">When all of these match</Typography>
        {conditions.map((condition, index) => (
          <ConditionFields key={condition.type} condition={condition} choices={[condition.type, ...free]} timezone={timezone}
            onChange={(next) => change(index, next)} onRemove={conditions.length > 1 ? () => setConditions(conditions.filter((_, i) => i !== index)) : undefined} />
        ))}
        {free[0] && conditions.length < MAX_CONDITIONS
          ? <Button variant="outlined" sx={{ justifySelf: 'start' }} onClick={() => setConditions([...conditions, newCondition(free[0]!)])}>Add condition</Button> : null}
        {countryAvailable ? null : <Typography variant="body2" color="textSecondary">Country isn’t available: this service doesn’t receive the visitor’s country yet.</Typography>}
      </Box>
    </FormDrawer>
  );
}

interface FieldProps { condition: RuleCondition; choices: ConditionType[]; timezone: string; onChange: (next: RuleCondition) => void; onRemove?: () => void }

function ConditionFields({ condition, choices, timezone, onChange, onRemove }: FieldProps) {
  const { type } = condition;
  const options = [...new Set([...optionsFor(type), ...(condition.values ?? [])])];
  return (
    <Paper variant="outlined" sx={{ p: 2, borderRadius: 2, display: 'grid', gap: 2 }}>
      <TextField select label="Condition" value={type} onChange={(e) => onChange(newCondition(e.target.value as ConditionType))}>
        {choices.map((t) => <MenuItem key={t} value={t}>{CONDITION_LABELS[t]}</MenuItem>)}
      </TextField>
      {type === 'time' ? (
        <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: '1fr 1fr' }}>
          <TextField type="time" label="From" required value={condition.from ?? ''} onChange={(e) => onChange({ ...condition, from: e.target.value })} slotProps={{ inputLabel: { shrink: true } }} />
          <TextField type="time" label="Until" required value={condition.to ?? ''} onChange={(e) => onChange({ ...condition, to: e.target.value })} slotProps={{ inputLabel: { shrink: true } }} />
        </Box>
      ) : (
        <Autocomplete multiple disableCloseOnSelect options={options} value={condition.values ?? []} getOptionLabel={(v) => valueLabel(type, v)}
          onChange={(_, values) => onChange({ ...condition, values })} renderInput={(p) => <TextField {...p} label="Is any of" />} />
      )}
      {type === 'time' || type === 'weekday' ? <Typography variant="body2" color="textSecondary">In {timezone} time.{type === 'time' ? ' An earlier end means the next day.' : ''}</Typography> : null}
      {type === 'language' ? <Typography variant="body2" color="textSecondary">The first language set in the visitor’s browser.</Typography> : null}
      {type === 'device' || type === 'operating_system' ? <Typography variant="body2" color="textSecondary">Many iPads report themselves as a Mac computer.</Typography> : null}
      {onRemove ? <Button color="error" sx={{ justifySelf: 'start' }} onClick={onRemove} aria-label={`Remove condition ${CONDITION_LABELS[type]}`}>Remove</Button> : null}
    </Paper>
  );
}
