import type { APIRequestContext, APIResponse } from '@playwright/test';
import { expect } from '@playwright/test';
import { MAIL_HTTP_PORT } from './settings';

/** Prepares data through the same address and headers the web app uses. What a test is about is done in the browser instead. */
export class Api {
  private token = '';
  constructor(private readonly request: APIRequestContext) {}

  async send<T>(method: 'GET' | 'POST' | 'PUT', path: string, data?: unknown): Promise<T> {
    let answer: APIResponse;
    for (let attempt = 1; ; attempt++) {
      const headers = { 'X-Session-Transport': 'cookie', ...(this.token ? { Authorization: `Bearer ${this.token}` } : {}) };
      answer = await this.request.fetch(`/api/v1${path}`, { method, data, headers });
      // The real limits apply to tests as well. Sign-in allows 20 a minute.
      if (answer.status() !== 429 || attempt === 8) break;
      await new Promise((resolve) => setTimeout(resolve, 10_000));
    }
    expect(answer.ok(), `${method} ${path}: ${answer.status()} ${await answer.text()}`).toBe(true);
    return ((await answer.json()) as { data: T }).data;
  }

  /** Later calls act as this person. The session cookie lands in the browser of the same context. */
  use(session: { accessToken: string }) {
    this.token = session.accessToken;
  }
}

/** The newest link sent to an address. Waits for the email. */
export async function emailedLink(request: APIRequestContext, address: string, path: string): Promise<string> {
  let link = '';
  await expect.poll(async () => {
    const messages = (await (await request.get(`http://127.0.0.1:${MAIL_HTTP_PORT}/messages`, { params: { to: address } })).json()) as { text: string }[];
    link = messages.flatMap((m) => m.text.match(/https?:\/\/\S+/g) ?? []).filter((l) => new URL(l).pathname === path).pop() ?? '';
    return link;
  }, { message: `an email to ${address} with a link to ${path}` }).not.toBe('');
  return link;
}

export const tokenOf = (link: string) => new URLSearchParams(new URL(link).hash.slice(1)).get('token')!;
