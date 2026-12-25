import { test as base, expect } from '@playwright/test';
import type { Browser, Page } from '@playwright/test';
import { Api, emailedLink, tokenOf } from './api';
import { PASSWORD, PLATFORM_ADMIN, WEB_URL } from './settings';

export type Plan = 'FREE' | 'BUSINESS' | 'PROFESSIONAL';
export interface Owner { email: string; organization: string; api: Api; page: Page }
interface Session { accessToken: string; user: unknown }

let counter = 0;
/** Unique in every run, so a database can be used again. */
export const unique = (name: string) => `${name}-${Date.now().toString(36)}${++counter}`;

interface TestFixtures {
  /** Set to true in a test that causes an error on purpose, for example with a wrong password. */
  allowConsoleErrors: boolean;
  /** Signs up a new organization with its own browser window and, if asked, a paid plan. */
  newOwner: (plan?: Plan) => Promise<Owner>;
  /** Fails a test when a page logs an error. */
  watch: (page: Page) => void;
  /** Someone who scans a code: another browser, without a session. example.com is a page on this machine that shows the opened address. */
  visitor: (options?: Parameters<Browser['newContext']>[0]) => Promise<Page>;
}

export const test = base.extend<TestFixtures, { platform: Api }>({
  allowConsoleErrors: [false, { option: true }],

  platform: [async ({ playwright }, provide) => {
    const request = await playwright.request.newContext({ baseURL: WEB_URL });
    const api = new Api(request);
    api.use(await api.send<Session>('POST', '/auth/login', PLATFORM_ADMIN));
    await provide(api);
    await request.dispose();
  }, { scope: 'worker' }],

  watch: async ({ allowConsoleErrors }, provide) => {
    const problems: string[] = [];
    await provide((page) => {
      page.on('console', (m) => { if (m.type() === 'error') problems.push(`${page.url()}: ${m.text()}`); });
      page.on('pageerror', (e) => problems.push(`${page.url()}: ${e.message}`));
    });
    if (!allowConsoleErrors) expect(problems, 'errors in the browser console').toEqual([]);
  },

  page: async ({ page, watch }, provide) => {
    watch(page);
    await provide(page);
  },

  newOwner: [async ({ browser, platform, watch }, provide) => {
    const contexts: { close: () => Promise<void> }[] = [];
    await provide(async (plan = 'FREE') => {
      const context = await browser.newContext({ baseURL: WEB_URL, locale: 'en-IN', timezoneId: 'Asia/Kolkata' });
      contexts.push(context);
      const organization = unique('Shop');
      const email = `${organization.toLowerCase()}@example.com`;
      const api = new Api(context.request);
      await api.send('POST', '/auth/signup', { email, name: 'Asha Rao', organizationName: organization });
      const token = tokenOf(await emailedLink(context.request, email, '/signup/confirm'));
      const session = await api.send<Session>('POST', '/auth/signup/confirm', { token, password: PASSWORD });
      api.use(session);
      if (plan !== 'FREE') {
        await api.send('POST', '/billing/checkout', { planCode: plan, billingCycle: 'yearly' });
        const open = await platform.send<{ paymentId: number; organizationName: string }[]>('GET', '/platform/payments');
        await platform.send('POST', `/platform/payments/${open.find((p) => p.organizationName === organization)!.paymentId}/confirm`, { reference: 'e2e' });
      }
      // The app remembers who signed in and then renews the session with the cookie.
      await context.addInitScript((user) => {
        if (!localStorage.getItem('qrmanager-auth')) localStorage.setItem('qrmanager-auth', JSON.stringify({ state: { user, isAuthenticated: true }, version: 0 }));
      }, session.user);
      const page = await context.newPage();
      watch(page);
      return { email, organization, api, page };
    });
    for (const context of contexts) await context.close();
  }, { timeout: 120_000 }],

  visitor: async ({ browser }, provide) => {
    const contexts: { close: () => Promise<void> }[] = [];
    await provide(async (options) => {
      const context = await browser.newContext(options);
      contexts.push(context);
      return context.newPage();
    });
    for (const context of contexts) await context.close();
  },
});

export { expect };

export async function signIn(page: Page, email: string, password = PASSWORD) {
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password').fill(password);
  for (;;) {
    const answer = page.waitForResponse((r) => r.url().endsWith('/auth/login'));
    await page.getByRole('button', { name: 'Sign in', exact: true }).click();
    if ((await answer).status() !== 429) return;
    test.slow(); // the limit of 20 sign-ins a minute, see api.ts
    await page.waitForTimeout(10_000);
  }
}

export interface QrCode { id: number; shortUrl: string }
export const createCode = (api: Api, name: string, url = 'http://example.com/menu') =>
  api.send<QrCode>('POST', '/qr-codes', { name, type: 'url', mode: 'dynamic', fields: { url } });
