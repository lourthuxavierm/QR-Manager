import { humanize } from '../../shared/utils/format';

export interface ValueChange { field: string; before: string; after: string; changed: boolean }

function parseObject(json: string | null): Record<string, unknown> | null {
  if (!json) return null;
  try {
    const value = JSON.parse(json) as unknown;
    return typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as Record<string, unknown>) : null;
  } catch {
    return null;
  }
}

/** "qrName" to "Name", "campaignName" to "Campaign name". */
const fieldLabel = (key: string) => humanize(key.replace(/^qrName$/, 'name').replace(/([A-Z])/g, ' $1').toLowerCase());

function show(value: unknown): string {
  if (value === null || value === undefined || value === '') return '';
  if (typeof value === 'boolean') return value ? 'Yes' : 'No';
  if (Array.isArray(value)) return value.map(show).join(', ');
  return typeof value === 'object' ? JSON.stringify(value) : String(value);
}

/** "Url: https://a, Reason: x" from the stored JSON. */
export function describeValues(json: string | null): string {
  if (!json) return '';
  const value = parseObject(json);
  if (!value) return json;
  return Object.entries(value).filter(([, v]) => show(v) !== '').map(([k, v]) => `${fieldLabel(k)}: ${show(v)}`).join(', ');
}

/** One row for each field, with the old and the new value next to each other. Empty on both sides is left out. */
export function compareValues(oldJson: string | null, newJson: string | null): ValueChange[] {
  const before = parseObject(oldJson) ?? (oldJson ? { value: oldJson } : {});
  const after = parseObject(newJson) ?? (newJson ? { value: newJson } : {});
  return [...new Set([...Object.keys(before), ...Object.keys(after)])]
    .map((key) => ({ field: fieldLabel(key), before: show(before[key]), after: show(after[key]) }))
    .filter((r) => r.before || r.after)
    .map((r) => ({ ...r, changed: r.before !== r.after }));
}

/** The start of a local day as an instant; `days` moves it, so "to 24 Dec" can include all of that day. */
export function dayStart(date: string, days = 0): string | undefined {
  if (!date) return undefined;
  const [y, m, d] = date.split('-').map(Number);
  const start = new Date(y, m - 1, d + days);
  return Number.isNaN(start.getTime()) ? undefined : start.toISOString();
}
