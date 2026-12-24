import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { api } from '../../core/api';
import { errorRate, statusLabel } from './api';
import { UsageReport } from './components/UsageReport';

vi.stubGlobal('ResizeObserver', class { observe() {} disconnect() {} });

const summary = { from: '2026-12-23', to: '2026-12-24', requests: 1200, errors: 3, averageMs: 41, daily: [{ date: '2026-12-23', requests: 200, errors: 0 }, { date: '2026-12-24', requests: 1000, errors: 3 }],
  keys: [{ apiKeyId: 7, keyName: 'Website', requests: 1200, errors: 3 }], endpoints: [{ method: 'GET', endpoint: '/api/v1/qr-codes/{id}', requests: 1200, rejected: 2, failed: 1, averageMs: 41 }] };
const call = { id: 1, occurredAt: '2026-12-24T06:00:00Z', apiKeyId: 7, keyName: 'Website', method: 'GET', endpoint: '/api/v1/qr-codes', status: 429, durationMs: 2, requestId: 'r1' };

describe('API usage', () => {
  it('names results and never rounds errors away', () => {
    expect([200, 401, 429, 418, 503].map(statusLabel)).toEqual(['200 Success', '401 Key refused', '429 Too many requests', '418 Rejected', '503 Failed']);
    expect([errorRate(0, 0), errorRate(0, 5), errorRate(3, 1200), errorRate(1, 4)]).toEqual(['0%', '0%', 'under 1%', '25%']);
  });

  it('shows totals and sends the chosen filters', async () => {
    const get = vi.spyOn(api, 'get').mockImplementation(((url: string) => Promise.resolve(url === '/api-keys' ? [] : url.endsWith('summary') ? summary : { items: [call], totalCount: 1, pageNumber: 1, pageSize: 25 })) as typeof api.get);
    render(<QueryClientProvider client={new QueryClient()}><UsageReport /></QueryClientProvider>);
    expect(await screen.findByText('under 1% of requests')).toBeInTheDocument();
    expect(await screen.findByText('429 Too many requests')).toBeInTheDocument();
    expect(screen.getByRole('img', { name: /^Requests per day.*1,200 in total/ })).toBeInTheDocument();
    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Result' }));
    fireEvent.click(await screen.findByRole('option', { name: 'Failed (5xx)' }));
    await waitFor(() => expect(get).toHaveBeenCalledWith('/api-keys/usage', expect.objectContaining({ result: 'failed', pageNumber: 1 })));
  });
});
