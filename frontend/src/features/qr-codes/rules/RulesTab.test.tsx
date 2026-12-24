import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { api } from '../../../core/api';
import { DEFAULT_DESIGN } from '../types';
import type { QrCodeDetail } from '../types';
import type { CodeRules } from './api';
import { RulesTab } from './RulesTab';

const code: QrCodeDetail = {
  id: 7, name: 'Menu', type: 'url', mode: 'dynamic', status: 'active', branchId: null, branchName: null, standardUrl: null, shortUrl: 'https://qr.example.com/r/a', destinationUrl: 'https://example.com/menu',
  tags: [], createdAt: '2026-12-24T00:00:00Z', updatedAt: '2026-12-24T00:00:00Z', content: '', fields: {}, design: DEFAULT_DESIGN, campaigns: [], createdByName: null,
};
const rules = ['iPhones', 'India', 'Weekend'].map((name, i) => ({ id: i + 1, name, url: `https://example.com/${i}`, enabled: true, conditions: [{ type: 'device' as const, values: ['mobile'] }] }));

/** An API that keeps the rules it is sent. */
function show(planAllows: boolean) {
  let saved: CodeRules = { timezone: 'Asia/Kolkata', planAllows, schedule: null, password: { hint: null, updatedAt: '2026-12-24T00:00:00Z' }, rules, countryAvailable: true };
  vi.spyOn(api, 'get').mockImplementation(() => Promise.resolve(saved) as never);
  const put = vi.spyOn(api, 'put').mockImplementation((_, body) => {
    saved = { ...saved, ...(body as object) };
    return Promise.resolve(saved) as never;
  });
  render(<QueryClientProvider client={new QueryClient()}><RulesTab code={code} canChange /></QueryClientProvider>);
  return put;
}

describe('RulesTab', () => {
  it('moves a rule with the keyboard and keeps the focus on it', async () => {
    const put = show(true);
    fireEvent.click(await screen.findByRole('button', { name: 'Move India up' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Move India down' })).toHaveFocus());
    expect((put.mock.calls[0]![1] as CodeRules).rules.map((r) => r.id)).toEqual([2, 1, 3]);
    expect(screen.getByRole('button', { name: 'Move India up' })).toBeDisabled();
  });

  it('only offers to remove or switch off when the plan has no rules', async () => {
    show(false);
    expect(await screen.findByText(/keep working/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Switch India off' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Delete India' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Remove' })).toBeEnabled();
    for (const name of ['Add rule', 'Add schedule', 'Save password', 'Edit India', 'Move India up']) expect(screen.queryByRole('button', { name })).toBeNull();
  });
});
