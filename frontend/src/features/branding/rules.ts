import { contrastWithWhite } from '../qr-codes/qrRenderer';
import type { CustomDomain } from './api';

export const LOGO_TYPES = ['image/png', 'image/jpeg', 'image/webp'];
export const MAX_LOGO_BYTES = 150 * 1024;

/** Buttons on the public page carry white text in the accent colour. The API checks the same value. */
export const accentProblem = (color: string): string | null =>
  contrastWithWhite(color) < 4.5 ? 'White text is hard to read on this colour. Choose a darker one.' : null;

/** Status in words; the colour of the chip only repeats it. */
export function domainState(d: CustomDomain): { chip: string; label: string } {
  if (d.status === 'revoked') return { chip: 'blocked', label: 'Moved to another organization' };
  if (d.status === 'pending') return { chip: 'pending', label: 'Waiting for DNS' };
  if (d.failingSince) return { chip: 'failed', label: 'DNS record missing' };
  if (d.isRetired) return { chip: 'inactive', label: 'Retired' };
  return { chip: 'active', label: 'Connected' };
}

/** The same rule as the API: only a healthy, verified domain may be printed in new codes. */
export const canTakeNewCodes = (d: CustomDomain) => d.status === 'verified' && !d.isRetired && !d.failingSince;
