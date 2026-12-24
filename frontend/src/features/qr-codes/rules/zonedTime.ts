/** Conversions between UTC and the wall clock of the organization's time zone, which may differ from the browser's. */

function wallClock(utc: number, timeZone: string): number {
  const parts = new Intl.DateTimeFormat('en-US', { timeZone, hourCycle: 'h23', year: 'numeric', month: 'numeric', day: 'numeric', hour: 'numeric', minute: 'numeric' }).formatToParts(utc);
  const part = (type: string) => Number(parts.find((p) => p.type === type)?.value);
  return Date.UTC(part('year'), part('month') - 1, part('day'), part('hour'), part('minute'));
}

/** The value for `<input type="datetime-local">`. */
export const toZonedInput = (iso: string, timeZone: string) => new Date(wallClock(Date.parse(iso), timeZone)).toISOString().slice(0, 16);

/** The UTC time of a wall clock value. A time that a clock change skips moves forward. */
export function fromZonedInput(value: string, timeZone: string): string {
  const wanted = Date.parse(`${value.slice(0, 16)}:00Z`);
  const offsetAt = (utc: number) => wallClock(utc, timeZone) - utc;
  const first = wanted - offsetAt(wanted);
  const second = wanted - offsetAt(first);
  const exact = [first, second].find((utc) => wallClock(utc, timeZone) === wanted);
  return new Date(exact ?? Math.max(first, second)).toISOString();
}

export const formatInZone = (iso: string, timeZone: string) =>
  new Intl.DateTimeFormat('en-IN', { timeZone, day: '2-digit', month: 'short', year: 'numeric', hour: 'numeric', minute: '2-digit' }).format(new Date(iso));
