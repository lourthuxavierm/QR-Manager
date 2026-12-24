import { Box, Button, Divider, Drawer, IconButton, Table, TableBody, TableCell, TableHead, TableRow, Typography } from '@mui/material';
import CloseIcon from '@mui/icons-material/Close';
import { formatDateTime, humanize } from '../../../shared/utils/format';
import { describeAction, describeActor } from '../api';
import type { AuditLogEntry } from '../api';
import { compareValues } from '../values';

const cell = { overflowWrap: 'anywhere', verticalAlign: 'top' } as const;

/** One entry: who, from where, and the old and new values side by side. */
export function AuditDetail({ entry, advanced, onClose, onRecord }: { entry: AuditLogEntry; advanced: boolean; onClose: () => void; onRecord: (entry: AuditLogEntry) => void }) {
  const changes = compareValues(entry.oldValues, entry.newValues);
  const facts: [string, string][] = [['Time', formatDateTime(entry.occurredAt)], ['By', describeActor(entry)], ['Record', `${humanize(entry.entityType)}${entry.entityId ? ` ${entry.entityId}` : ''}`]];
  if (advanced) facts.push(['IP address', entry.ipAddress ?? 'Not recorded'], ['Browser', entry.userAgent ?? 'Not recorded'], ['Request ID', entry.requestId ?? 'Not recorded']);
  return (
    <Drawer anchor="right" open onClose={onClose} slotProps={{ paper: { sx: { width: 560, maxWidth: '100%' }, role: 'dialog', 'aria-labelledby': 'audit-detail-title' } }}>
      <Box sx={{ px: 3, py: 2, display: 'flex', alignItems: 'center', justifyContent: 'space-between' }}>
        <Typography variant="h6" component="h2" id="audit-detail-title">{describeAction(entry.action)}</Typography>
        <IconButton onClick={onClose} size="small" aria-label="Close"><CloseIcon /></IconButton>
      </Box>
      <Divider />
      <Box sx={{ px: { xs: 2, sm: 3 }, py: 2, display: 'grid', gap: 2, minWidth: 0 }}>
        <Box component="dl" sx={{ m: 0, display: 'grid', gridTemplateColumns: '110px minmax(0, 1fr)', rowGap: 1 }}>
          {facts.map(([name, value]) => [<Typography key={name} component="dt" variant="body2" color="textSecondary">{name}</Typography>, <Typography key={`${name}-value`} component="dd" variant="body2" sx={{ m: 0, overflowWrap: 'anywhere' }}>{value}</Typography>])}
        </Box>
        {changes.length ? (
          <Table size="small" sx={{ tableLayout: 'fixed' }}>
            <TableHead><TableRow><TableCell sx={{ width: '28%' }}>Field</TableCell><TableCell>Before</TableCell><TableCell>After</TableCell></TableRow></TableHead>
            <TableBody>
              {changes.map((c) => <TableRow key={c.field}><TableCell sx={cell}>{c.field}</TableCell><TableCell sx={cell}>{c.before || '—'}</TableCell><TableCell sx={{ ...cell, fontWeight: c.changed ? 600 : undefined }}>{c.after || '—'}</TableCell></TableRow>)}
            </TableBody>
          </Table>
        ) : <Typography variant="body2" color="textSecondary">No values were recorded for this action.</Typography>}
        {entry.entityId ? <Box><Button size="small" onClick={() => onRecord(entry)}>Show everything about this record</Button></Box> : null}
      </Box>
    </Drawer>
  );
}
