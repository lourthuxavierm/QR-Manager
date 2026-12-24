'use client';

import ArrowDownwardIcon from '@mui/icons-material/ArrowDownward';
import ArrowUpwardIcon from '@mui/icons-material/ArrowUpward';
import { Alert, Autocomplete, Box, Button, FormControlLabel, IconButton, MenuItem, Paper, Switch, TextField, Typography } from '@mui/material';
import NextLink from 'next/link';
import { useEffect, useId, useRef, useState } from 'react';
import type { ReactNode } from 'react';
import { usePermission } from '../../../core/auth';
import { ConfirmDialog, DeleteDialog } from '../../../shared/components/ConfirmDialog/ConfirmDialog';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { QueryBoundary } from '../../../shared/components/QueryBoundary/QueryBoundary';
import { StatusChip } from '../../../shared/components/StatusChip/StatusChip';
import { useSave } from '../../../shared/hooks/useSave';
import type { QrCodeDetail } from '../types';
import { rulesApi, useCodeRules } from './api';
import type { CodeRules, ScheduleState, TestResult, VisitorRule } from './api';
import { COUNTRY_CODES, DEVICES, LANGUAGE_CODES, MAX_RULES, SYSTEMS, countryName, describeCondition, describeResult, languageName, moveRule } from './conditions';
import { RuleDrawer } from './RuleDrawer';
import { formatInZone, fromZonedInput, toZonedInput } from './zonedTime';

/** Two rights, because after a plan ends rules can still be removed or switched off. */
interface Rights { canRemove: boolean; canEdit: boolean }
interface CardProps extends Rights { id: number; data: CodeRules }

export function RulesTab({ code, canChange }: { code: QrCodeDetail; canChange: boolean }) {
  const canUpgrade = usePermission('billing.view');
  return (
    <QueryBoundary query={useCodeRules(code.id)}>
      {(data) => {
        const card = { id: code.id, data, canRemove: canChange, canEdit: canChange && data.planAllows };
        return (
          <Box sx={{ display: 'grid', gap: 3, gridTemplateColumns: 'minmax(0, 1fr)' }}>
            {data.planAllows ? null : (
              <Alert severity="info" action={canUpgrade ? <Button color="inherit" size="small" component={NextLink} href="/billing">See plans</Button> : undefined}>
                Schedules, passwords and visitor rules aren’t included in your plan. The ones you already have keep working, and you can remove them or switch them off.
              </Alert>
            )}
            <Box sx={{ display: 'grid', gap: 3, gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: 'repeat(2, minmax(0, 1fr))' }, alignItems: 'start' }}>
              <ScheduleCard key={`s${JSON.stringify(data.schedule)}`} {...card} />
              <PasswordCard key={`p${data.password?.updatedAt}`} {...card} />
            </Box>
            <VisitorRules {...card} destination={code.destinationUrl} />
            <TestBox id={code.id} data={data} />
          </Box>
        );
      }}
    </QueryBoundary>
  );
}

function Card({ title, chip, action, children }: { title: string; chip?: ReactNode; action?: ReactNode; children: ReactNode }) {
  const titleId = useId();
  return (
    <Paper component="section" aria-labelledby={titleId} variant="outlined" sx={{ p: 2.5, borderRadius: 2, minWidth: 0 }}>
      <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', flexWrap: 'wrap', mb: 1 }}>
        <Typography id={titleId} variant="h5" component="h2">{title}</Typography>{chip}
        {action ? <Box sx={{ ml: 'auto' }}>{action}</Box> : null}
      </Box>
      {children}
    </Paper>
  );
}

const STATE: Record<ScheduleState, [string, string]> = { open: ['active', 'Open now'], not_started: ['pending', 'Not started'], ended: ['expired', 'Ended'] };

function ScheduleCard({ id, data: { schedule, timezone }, canRemove, canEdit }: CardProps) {
  const [start, setStart] = useState(toZonedInput(schedule?.startsAt ?? new Date().toISOString(), timezone));
  const [end, setEnd] = useState(schedule?.endsAt ? toZonedInput(schedule.endsAt, timezone) : '');
  const [fallback, setFallback] = useState(schedule?.fallbackUrl ?? '');
  const [removing, setRemoving] = useState(false);
  const save = useSave({
    save: () => rulesApi.saveSchedule(id, { enabled: true, startsAt: fromZonedInput(start, timezone), endsAt: end ? fromZonedInput(end, timezone) : null, fallbackUrl: fallback || null }),
    refresh: ['qr-codes'], success: 'Schedule saved.',
  });
  const remove = useSave({ save: () => rulesApi.saveSchedule(id, { enabled: false }), refresh: ['qr-codes'], success: 'Schedule removed.' });
  return (
    <Card title="Schedule" chip={schedule ? <StatusChip status={STATE[schedule.state][0]} label={STATE[schedule.state][1]} /> : null}>
      <Typography variant="body2" color="textSecondary" sx={{ mb: 2 }}>
        {schedule ? `Opens from ${formatInZone(schedule.startsAt, timezone)}${schedule.endsAt ? ` until ${formatInZone(schedule.endsAt, timezone)}` : ', with no end'}. ` : 'The code always works. Set a start and an end if it should not. '}Times are in {timezone} time.
      </Typography>
      {canEdit ? (
        <Box component="form" onSubmit={(e) => { e.preventDefault(); save.mutate(); }} sx={{ display: 'grid', gap: 2, gridTemplateColumns: 'minmax(0, 1fr)' }}>
          <ErrorNotice error={save.error} />
          <TextField type="datetime-local" label="Start" required value={start} onChange={(e) => setStart(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
          <TextField type="datetime-local" label="End (optional)" value={end} onChange={(e) => setEnd(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
          <TextField label="Link outside these times (optional)" value={fallback} onChange={(e) => setFallback(e.target.value)} helperText="Without it people see a short notice. A password isn’t asked for this link." slotProps={{ htmlInput: { maxLength: 2048 } }} />
          <Box sx={{ display: 'flex', gap: 1 }}>
            <Button type="submit" variant="contained" disabled={save.isPending}>{schedule ? 'Save schedule' : 'Add schedule'}</Button>
            {schedule ? <Button color="error" onClick={() => setRemoving(true)}>Remove</Button> : null}
          </Box>
        </Box>
      ) : schedule && canRemove ? <Button color="error" onClick={() => setRemoving(true)}>Remove</Button> : null}
      <ConfirmDialog open={removing} title="Remove the schedule?" message={<><ErrorNotice error={remove.error} />The code opens its link at any time.</>} confirmLabel="Remove" danger loading={remove.isPending} onConfirm={() => remove.mutate()} onCancel={() => setRemoving(false)} />
    </Card>
  );
}

function PasswordCard({ id, data: { password: current, timezone }, canRemove, canEdit }: CardProps) {
  const [password, setPassword] = useState('');
  const [visible, setVisible] = useState(false);
  const [hint, setHint] = useState(current?.hint ?? '');
  const [removing, setRemoving] = useState(false);
  const save = useSave({ save: () => rulesApi.savePassword(id, { enabled: true, password: password || null, hint: hint || null }), refresh: ['qr-codes'], success: 'Password settings saved.' });
  const remove = useSave({ save: () => rulesApi.savePassword(id, { enabled: false }), refresh: ['qr-codes'], success: 'Password removed.' });
  return (
    <Card title="Password" chip={current ? <StatusChip status="active" label="On" /> : null}>
      <Typography variant="body2" color="textSecondary" sx={{ mb: 2 }}>
        {current ? `Visitors enter a password first. Last changed ${formatInZone(current.updatedAt, timezone)}.${canEdit ? '' : current.hint ? ` Hint: ${current.hint}` : ''}` : 'Ask visitors for a password before the link opens. Everyone uses the same one.'}
      </Typography>
      {canEdit ? (
        <Box component="form" onSubmit={(e) => { e.preventDefault(); save.mutate(); }} sx={{ display: 'grid', gap: 2, gridTemplateColumns: 'minmax(0, 1fr)' }}>
          <ErrorNotice error={save.error} />
          <TextField label={current ? 'New password (leave empty to keep it)' : 'Password'} type={visible ? 'text' : 'password'} autoComplete="new-password" required={!current} value={password} onChange={(e) => setPassword(e.target.value)}
            helperText="At least 6 characters. Longer and not a common word is safer. We can’t show it again." slotProps={{ htmlInput: { minLength: 6, maxLength: 100 } }} />
          <FormControlLabel control={<Switch checked={visible} onChange={(e) => setVisible(e.target.checked)} />} label="Show what I type" />
          <TextField label="Hint (optional)" value={hint} onChange={(e) => setHint(e.target.value)} helperText="Everyone who scans the code sees it" slotProps={{ htmlInput: { maxLength: 160 } }} />
          <Box sx={{ display: 'flex', gap: 1 }}>
            <Button type="submit" variant="contained" disabled={save.isPending || (!!current && !password && hint === (current.hint ?? ''))}>{current ? 'Save password' : 'Add password'}</Button>
            {current ? <Button color="error" onClick={() => setRemoving(true)}>Remove</Button> : null}
          </Box>
        </Box>
      ) : current && canRemove ? <Button color="error" onClick={() => setRemoving(true)}>Remove</Button> : null}
      <ConfirmDialog open={removing} title="Remove the password?" message={<><ErrorNotice error={remove.error} />Anyone who scans the code can open its link.</>} confirmLabel="Remove" danger loading={remove.isPending} onConfirm={() => remove.mutate()} onCancel={() => setRemoving(false)} />
    </Card>
  );
}

function VisitorRules({ id, data: { rules, timezone, countryAvailable }, canRemove, canEdit, destination }: CardProps & { destination: string | null }) {
  const [editing, setEditing] = useState<{ index: number | null } | null>(null);
  const [deleting, setDeleting] = useState<VisitorRule | null>(null);
  const [moved, setMoved] = useState('');
  const list = useRef<HTMLOListElement>(null);
  const refocus = useRef<{ id: number | null; step: -1 | 1 } | null>(null);
  const save = useSave({ save: (next: VisitorRule[]) => rulesApi.saveRules(id, next), refresh: ['qr-codes'], success: 'Rules saved.', onDone: () => { setEditing(null); setDeleting(null); } });
  const move = useSave({
    save: ({ index, step }: { index: number; step: -1 | 1 }) => rulesApi.saveRules(id, moveRule(rules, index, step)), refresh: ['qr-codes'],
    onDone: (_, { index, step }) => setMoved(`${rules[index]?.name} is now rule ${index + step + 1} of ${rules.length}.`),
  });
  const startMove = (index: number, step: -1 | 1) => {
    if (move.isPending) return;
    refocus.current = { id: rules[index]?.id ?? null, step };
    move.mutate({ index, step }, { onError: () => { refocus.current = null; } });
  };
  // Moving the row drops the focus: put it back on the same button, or on the other one at an end of the list.
  useEffect(() => {
    const target = refocus.current;
    if (!target) return;
    refocus.current = null;
    const buttons = list.current?.children[rules.findIndex((r) => r.id === target.id)]?.querySelectorAll<HTMLButtonElement>('button[data-move]');
    const wanted = buttons?.[target.step < 0 ? 0 : 1];
    (wanted?.disabled ? buttons?.[target.step < 0 ? 1 : 0] : wanted)?.focus();
  }, [rules]);
  const close = () => { setEditing(null); setDeleting(null); save.reset(); };
  const editedRule = editing?.index == null ? null : rules[editing.index] ?? null;
  const store = (rule: VisitorRule) => save.mutate(editedRule ? rules.map((r) => (r.id === editedRule.id ? rule : r)) : [...rules, rule]);

  return (
    <Card title="Visitor rules" action={canEdit ? <Button variant="contained" disabled={rules.length >= MAX_RULES} onClick={() => setEditing({ index: null })}>Add rule</Button> : null}>
      <Typography variant="body2" color="textSecondary" sx={{ mb: 2 }}>Send some visitors to another link, for example iPhones to the App Store. The first rule that matches is used.</Typography>
      {editing || deleting ? null : <ErrorNotice error={save.error ?? move.error} />}
      <Box role="status" sx={{ position: 'absolute', width: '1px', height: '1px', overflow: 'hidden', clipPath: 'inset(50%)' }}>{moved}</Box>
      <Box component="ol" ref={list} sx={{ listStyle: 'none', m: 0, p: 0 }}>
        {rules.map((rule, index) => (
          <Box component="li" key={rule.id} sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'flex-start', py: 1.5, borderTop: 1, borderColor: 'divider' }}>
            {canEdit ? (
              <Box sx={{ display: 'flex' }}>
                <IconButton data-move size="small" aria-label={`Move ${rule.name} up`} disabled={index === 0} onClick={() => startMove(index, -1)}><ArrowUpwardIcon fontSize="small" /></IconButton>
                <IconButton data-move size="small" aria-label={`Move ${rule.name} down`} disabled={index === rules.length - 1} onClick={() => startMove(index, 1)}><ArrowDownwardIcon fontSize="small" /></IconButton>
              </Box>
            ) : null}
            <Box sx={{ flex: '1 1 220px', minWidth: 0, overflowWrap: 'anywhere' }}>
              <Typography sx={{ fontWeight: 600 }}>{index + 1}. {rule.name}{rule.enabled ? '' : ' (off)'}</Typography>
              <Typography variant="body2">{rule.conditions.length ? rule.conditions.map(describeCondition).join(', and ') : 'The conditions can’t be read, so this rule is skipped. Edit or delete it.'}</Typography>
              <Typography variant="body2" color="textSecondary">Opens {rule.url}</Typography>
              {!countryAvailable && rule.conditions.some((c) => c.type === 'country') ? <Typography variant="body2" color="warning">Never matches: this service doesn’t receive the visitor’s country yet.</Typography> : null}
            </Box>
            {canRemove ? (
              <Box sx={{ display: 'flex', gap: 0.5, flexWrap: 'wrap' }}>
                {canEdit || rule.enabled ? <Button disabled={save.isPending} aria-label={`Switch ${rule.name} ${rule.enabled ? 'off' : 'on'}`} onClick={() => save.mutate(rules.map((r) => (r.id === rule.id ? { ...r, enabled: !r.enabled } : r)))}>{rule.enabled ? 'Switch off' : 'Switch on'}</Button> : null}
                {canEdit ? <Button aria-label={`Edit ${rule.name}`} onClick={() => setEditing({ index })}>Edit</Button> : null}
                <Button color="error" aria-label={`Delete ${rule.name}`} onClick={() => setDeleting(rule)}>Delete</Button>
              </Box>
            ) : null}
          </Box>
        ))}
      </Box>
      <Box sx={{ py: 1.5, borderTop: 1, borderColor: 'divider', overflowWrap: 'anywhere' }}>
        <Typography sx={{ fontWeight: 600 }}>{rules.length ? 'Everyone else' : 'Everyone'}</Typography>
        <Typography variant="body2" color="textSecondary">Opens {destination}</Typography>
      </Box>
      {editing ? <RuleDrawer rule={editedRule} timezone={timezone} countryAvailable={countryAvailable} error={save.error} saving={save.isPending} onSave={store} onClose={close} /> : null}
      <DeleteDialog open={!!deleting} title="Delete this rule?" message={<><ErrorNotice error={save.error} />Visitors it matched go to the next matching rule or the normal destination.</>} loading={save.isPending} onConfirm={() => save.mutate(rules.filter((r) => r.id !== deleting?.id))} onCancel={close} />
    </Card>
  );
}

function TestBox({ id, data: { timezone, countryAvailable } }: { id: number; data: CodeRules }) {
  const [device, setDevice] = useState('mobile');
  const [system, setSystem] = useState('android');
  const [country, setCountry] = useState<string | null>(null);
  const [language, setLanguage] = useState<string | null>(null);
  const [at, setAt] = useState('');
  const [result, setResult] = useState<TestResult | null>(null);
  const test = useSave({ save: () => rulesApi.test(id, { device, operatingSystem: system, country, language, at: at ? fromZonedInput(at, timezone) : null }), refresh: [], onDone: setResult });
  return (
    <Card title="Test">
      <Typography variant="body2" color="textSecondary" sx={{ mb: 2 }}>See what a visitor gets with the saved rules. A test isn’t counted as a scan.</Typography>
      <Box component="form" onSubmit={(e) => { e.preventDefault(); setResult(null); test.mutate(); }}>
        <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: 'minmax(0, 1fr)', sm: 'repeat(2, minmax(0, 1fr))', lg: 'repeat(3, minmax(0, 1fr))' }, mb: 2 }}>
          <TextField select label="Device" value={device} onChange={(e) => setDevice(e.target.value)}>{Object.entries(DEVICES).map(([v, label]) => <MenuItem key={v} value={v}>{label}</MenuItem>)}</TextField>
          <TextField select label="Operating system" value={system} onChange={(e) => setSystem(e.target.value)}>{Object.entries(SYSTEMS).map(([v, label]) => <MenuItem key={v} value={v}>{label}</MenuItem>)}</TextField>
          <Autocomplete options={COUNTRY_CODES} value={country} onChange={(_, v) => setCountry(v)} getOptionLabel={countryName} renderInput={(p) => <TextField {...p} label="Country" helperText={countryAvailable ? undefined : 'Real scans have no country yet'} />} />
          <Autocomplete options={LANGUAGE_CODES} value={language} onChange={(_, v) => setLanguage(v)} getOptionLabel={languageName} renderInput={(p) => <TextField {...p} label="Browser language" />} />
          <TextField type="datetime-local" label="Date and time" value={at} onChange={(e) => setAt(e.target.value)} helperText={`Empty means now. In ${timezone} time.`} slotProps={{ inputLabel: { shrink: true } }} />
        </Box>
        <ErrorNotice error={test.error} />
        <Button type="submit" variant="outlined" disabled={test.isPending}>Test</Button>
      </Box>
      <Box role="status">{result ? <Alert role="presentation" severity={result.outcome === 'redirect' ? 'success' : 'info'} sx={{ mt: 2, overflowWrap: 'anywhere' }}>{describeResult(result)}</Alert> : null}</Box>
    </Card>
  );
}
