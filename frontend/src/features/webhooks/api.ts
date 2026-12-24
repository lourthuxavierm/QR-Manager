import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';
import type { PagedResult } from '../../core/types';

export interface Webhook { id: number; url: string; description: string | null; events: string[]; isEnabled: boolean; failingSince: string | null; turnedOffByFailures: string | null; oldSecretUntil: string | null; createdAt: string }
export interface WebhookList { includedInPlan: boolean; webhooks: Webhook[] }
export interface WebhookEvent { type: string; description: string }
export interface SaveWebhook { url: string; description: string | null; events: string[]; isEnabled: boolean }
export interface WebhookSecret { webhook: Webhook; secret: string }
export type DeliveryStatus = 'pending' | 'succeeded' | 'failed' | 'cancelled';
export interface Delivery { id: number; eventId: string; eventType: string; status: DeliveryStatus; attempts: number; responseStatus: number | null; responseBody: string | null; error: string | null; payload: string; createdAt: string; lastAttemptAt: string | null; nextAttemptAt: string | null }

export const webhooksApi = {
  create: (body: SaveWebhook) => api.post<WebhookSecret>('/webhooks', body),
  update: (id: number, body: SaveWebhook) => api.put<Webhook>(`/webhooks/${id}`, body),
  remove: (id: number) => api.delete(`/webhooks/${id}`),
  rotateSecret: (id: number) => api.post<WebhookSecret>(`/webhooks/${id}/rotate-secret`),
  sendTest: (id: number) => api.post(`/webhooks/${id}/test`),
  sendAgain: (id: number, deliveryId: number) => api.post(`/webhooks/${id}/deliveries/${deliveryId}/send-again`),
};

export const useWebhooks = () => useQuery({ queryKey: ['webhooks'], queryFn: () => api.get<WebhookList>('/webhooks') });
export const useWebhookEvents = () => useQuery({ queryKey: ['webhook-events'], queryFn: () => api.get<WebhookEvent[]>('/webhooks/events'), staleTime: Infinity });

/** Looks again every few seconds while something on the page is still waiting. */
export const useDeliveries = (id: number, query: { pageNumber: number; pageSize: number; status?: DeliveryStatus }) =>
  useQuery({
    queryKey: ['webhook-deliveries', id, query],
    queryFn: () => api.get<PagedResult<Delivery>>(`/webhooks/${id}/deliveries`, query),
    placeholderData: keepPreviousData,
    refetchInterval: (q) => (q.state.data?.items.some((d) => d.status === 'pending') ? 5000 : false),
  });

/** The state of a webhook in one word, worst first. */
export function webhookState(webhook: Pick<Webhook, 'isEnabled' | 'failingSince' | 'turnedOffByFailures'>, includedInPlan: boolean): { status: string; label: string } {
  if (webhook.turnedOffByFailures && !webhook.isEnabled) return { status: 'failed', label: 'Turned off after failures' };
  if (!webhook.isEnabled) return { status: 'off', label: 'Off' };
  if (!includedInPlan) return { status: 'paused', label: 'Not in your plan' };
  return webhook.failingSince ? { status: 'overdue', label: 'Failing' } : { status: 'active', label: 'On' };
}

/** Payloads are stored exactly as sent; this only adds line breaks. */
export function prettyJson(text: string): string {
  try {
    return JSON.stringify(JSON.parse(text), null, 2);
  } catch {
    return text;
  }
}

export const VERIFY_EXAMPLE = `const crypto = require('node:crypto');

// body: the raw request body as text, before any JSON parsing
function isFromQrManager(body, header, secret) {
  const parts = header.split(',').map((p) => p.split('='));
  const time = parts.find(([k]) => k === 't')?.[1];
  if (!time || Math.abs(Date.now() / 1000 - Number(time)) > 300) return false;
  const expected = crypto.createHmac('sha256', secret)
    .update(time + '.' + body).digest();
  return parts.filter(([k]) => k === 'v1').some(([, v]) => {
    const given = Buffer.from(v, 'hex');
    return given.length === expected.length
      && crypto.timingSafeEqual(given, expected);
  });
}

// isFromQrManager(rawBody, req.headers['qrmanager-signature'], 'whsec_...')`;
