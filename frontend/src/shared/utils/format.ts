const date = new Intl.DateTimeFormat('en-IN', { day: '2-digit', month: 'short', year: 'numeric' });
const dateTime = new Intl.DateTimeFormat('en-IN', { day: '2-digit', month: 'short', year: 'numeric', hour: 'numeric', minute: '2-digit' });
const time = new Intl.DateTimeFormat('en-IN', { hour: 'numeric', minute: '2-digit' });
const number = new Intl.NumberFormat('en-IN');

/** A calendar date ("2026-12-24") is shown as that day in every time zone. */
const parse = (value: string | number) => new Date(typeof value === 'string' && value.length === 10 ? `${value}T00:00:00` : value);

export const formatDate = (value?: string | null) => (value ? date.format(parse(value)) : '—');
export const formatDateTime = (value?: string | null) => (value ? dateTime.format(parse(value)) : '—');
export const formatTime = (value: number) => time.format(value);
export const formatNumber = (value: number) => number.format(value);
export const formatMoney = (value: number, currency = 'INR') =>
  new Intl.NumberFormat('en-IN', { style: 'currency', currency, minimumFractionDigits: Number.isInteger(value) ? 0 : 2 }).format(value);

/** "past_due" to "Past due", "qr.created" to "Qr created". */
export function humanize(code: string): string {
  const text = code.replace(/[_.]+/g, ' ').trim();
  return text.charAt(0).toUpperCase() + text.slice(1);
}

/** The value for `<input type="date">`, in local time. */
export const toDateInput = (value: Date) => `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}`;
