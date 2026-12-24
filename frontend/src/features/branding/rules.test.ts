import type { CustomDomain } from './api';
import { accentProblem, canTakeNewCodes, domainState } from './rules';

const domain: CustomDomain = { id: 1, name: 'qr.shop.com', status: 'verified', isDefault: false, isRetired: false, verifiedAt: '2026-12-24', lastCheckedAt: null, failingSince: null, codeCount: 0, records: [] };

describe('branding rules', () => {
  it('accepts only accent colours that white text can be read on', () => {
    expect(accentProblem('#0A3D91')).toBeNull();
    expect(accentProblem('#767676')).toBeNull();
    for (const color of ['#777777', '#FFD400', '#1677FF', '#FFFFFF']) expect(accentProblem(color)).not.toBeNull();
  });

  it('offers a domain for new codes only while it is healthy', () => {
    expect(canTakeNewCodes(domain)).toBe(true);
    for (const change of [{ status: 'pending' }, { status: 'revoked' }, { isRetired: true }, { failingSince: '2026-12-24' }] as Partial<CustomDomain>[]) expect(canTakeNewCodes({ ...domain, ...change })).toBe(false);
  });

  it('names the most important state', () => {
    expect(domainState(domain).label).toBe('Connected');
    expect(domainState({ ...domain, isRetired: true, failingSince: '2026-12-24' }).label).toBe('DNS record missing');
    expect(domainState({ ...domain, status: 'pending' }).label).toBe('Waiting for DNS');
  });
});
