import { ApiRequestError, isPlanLimit } from '../core/api/errors';
import { formatDate, formatMoney } from '../shared/utils/format';
import { axisTop } from './analytics/components/ScanTrend';
import { describeValues } from './audit/pages/AuditLogPage';
import { safePath } from './auth/useLinkToken';

describe('helpers', () => {
  it('only returns to pages of this site after sign-in', () => {
    expect(safePath('/qr-codes/5')).toBe('/qr-codes/5');
    for (const bad of [null, 'https://evil.example', '//evil.example', '/\\evil.example', 'javascript:alert(1)']) expect(safePath(bad)).toBe('/');
  });

  it('rounds the chart axis up to a readable number', () => {
    expect([0, 3, 7, 41, 100, 101].map(axisTop)).toEqual([4, 4, 10, 50, 100, 200]);
  });

  it('formats money and calendar dates for India', () => {
    expect(formatMoney(124990)).toBe('₹1,24,990');
    expect(formatMoney(588.82)).toBe('₹588.82');
    expect(formatDate('2026-12-24')).toContain('24');
    expect(formatDate(null)).toBe('—');
  });

  it('tells a plan limit from a missing permission', () => {
    expect(isPlanLimit(new ApiRequestError('x', 403, { errors: ['PLAN_LIMIT', 'campaigns'] }))).toBe(true);
    expect(isPlanLimit(new ApiRequestError('x', 403))).toBe(false);
  });

  it('shows audit values as text', () => {
    expect(describeValues('{"url":"https://a.com","reason":null,"branchId":4}')).toBe('Url: https://a.com, Branch id: 4');
    expect(describeValues('not json')).toBe('not json');
  });
});
