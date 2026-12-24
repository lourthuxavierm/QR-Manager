import { describeCondition, describeResult, moveRule, ruleProblem } from './conditions';
import type { VisitorRule } from './api';
import { fromZonedInput, toZonedInput } from './zonedTime';

const rule = (id: number): VisitorRule => ({ id, name: `r${id}`, url: 'https://example.com', enabled: true, conditions: [] });

describe('zoned time', () => {
  it('converts both ways in the organization’s zone, not the browser’s', () => {
    expect(fromZonedInput('2026-12-25T10:00', 'Asia/Kolkata')).toBe('2026-12-25T04:30:00.000Z');
    expect(toZonedInput('2026-12-25T18:30:00Z', 'Asia/Kolkata')).toBe('2026-12-26T00:00');
    for (const zone of ['Asia/Kolkata', 'Asia/Kathmandu', 'America/New_York', 'Pacific/Auckland', 'UTC'])
      for (const value of ['2026-01-01T00:00', '2026-07-01T23:59', '2028-02-29T12:30']) expect(toZonedInput(fromZonedInput(value, zone), zone)).toBe(value);
  });

  it('handles the hours around a clock change', () => {
    // 2026-03-08 in New York: 02:00 becomes 03:00. 2026-11-01: 02:00 becomes 01:00.
    expect(fromZonedInput('2026-03-08T01:30', 'America/New_York')).toBe('2026-03-08T06:30:00.000Z');
    expect(fromZonedInput('2026-03-08T03:30', 'America/New_York')).toBe('2026-03-08T07:30:00.000Z');
    expect(toZonedInput(fromZonedInput('2026-03-08T02:30', 'America/New_York'), 'America/New_York')).toBe('2026-03-08T03:30');
    expect(toZonedInput(fromZonedInput('2026-11-01T01:30', 'America/New_York'), 'America/New_York')).toBe('2026-11-01T01:30');
  });
});

describe('visitor rules', () => {
  it('describes conditions in words', () => {
    expect(describeCondition({ type: 'country', values: ['IN', 'SG'] })).toBe('Country is India or Singapore');
    expect(describeCondition({ type: 'language', values: ['hi'] })).toBe('Language is Hindi');
    expect(describeCondition({ type: 'time', from: '22:00', to: '06:00' })).toBe('Time is 22:00 to 06:00 the next day');
    expect(describeCondition({ type: 'time', from: '18:00', to: '00:00' })).toBe('Time is 18:00 to 00:00');
  });

  it('finds incomplete conditions', () => {
    expect(ruleProblem([])).toMatch(/at least one condition/);
    expect(ruleProblem([{ type: 'device', values: [] }])).toMatch(/Device/);
    expect(ruleProblem([{ type: 'time', from: '09:00', to: '09:00' }])).toMatch(/different/);
    expect(ruleProblem([{ type: 'device', values: ['mobile'] }, { type: 'time', from: '09:00', to: '10:00' }])).toBeNull();
  });

  it('moves a rule one place', () => {
    expect(moveRule([rule(1), rule(2), rule(3)], 2, -1).map((r) => r.id)).toEqual([1, 3, 2]);
    expect(moveRule([rule(1), rule(2), rule(3)], 0, 1).map((r) => r.id)).toEqual([2, 1, 3]);
  });

  it('explains a test result', () => {
    const base = { outcome: 'redirect', url: 'https://a.com', ruleName: null, schedule: 'open' as const, asksPassword: false };
    expect(describeResult({ ...base, ruleName: 'iPhones', asksPassword: true })).toBe('Opens https://a.com (rule “iPhones”). The visitor enters the password first.');
    expect(describeResult({ ...base, schedule: 'ended' })).toContain('fallback');
    expect(describeResult({ ...base, outcome: 'ended', url: null })).toContain('has ended');
  });
});
