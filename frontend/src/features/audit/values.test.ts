import { prettyJson, webhookState } from '../webhooks/api';
import { compareValues, dayStart } from './values';

describe('audit values', () => {
  it('puts old and new values side by side', () => {
    expect(compareValues('{"qrName":"Menu","branchId":null,"kept":"a"}', '{"qrName":"Lunch","branchId":4,"kept":"a","empty":null}')).toEqual([
      { field: 'Name', before: 'Menu', after: 'Lunch', changed: true },
      { field: 'Branch id', before: '', after: '4', changed: true },
      { field: 'Kept', before: 'a', after: 'a', changed: false },
    ]);
    expect(compareValues(null, '{"enabled":false,"events":["a","b"]}').map((r) => r.after)).toEqual(['No', 'a, b']);
    expect(compareValues(null, 'not json')).toEqual([{ field: 'Value', before: '', after: 'not json', changed: true }]);
  });

  it('turns a day into the instant it starts here', () => {
    expect(dayStart('')).toBeUndefined();
    expect(new Date(dayStart('2026-12-31', 1)!).getFullYear()).toBe(2027);
    expect(new Date(dayStart('2026-12-31')!).getHours()).toBe(0);
  });
});

describe('webhooks', () => {
  const on = { isEnabled: true, failingSince: null, turnedOffByFailures: null };

  it('says why nothing is sent', () => {
    expect(webhookState(on, true).label).toBe('On');
    expect(webhookState(on, false).label).toBe('Not in your plan');
    expect(webhookState({ ...on, failingSince: '2026-12-24' }, true).label).toBe('Failing');
    expect(webhookState({ ...on, isEnabled: false }, true).label).toBe('Off');
    expect(webhookState({ isEnabled: false, failingSince: '2026-12-20', turnedOffByFailures: '2026-12-24' }, true).label).toBe('Turned off after failures');
  });

  it('formats a payload without losing it', () => {
    expect(prettyJson('{"id":1}')).toBe('{\n  "id": 1\n}');
    expect(prettyJson('oops')).toBe('oops');
  });
});
