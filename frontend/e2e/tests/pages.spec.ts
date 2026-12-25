import { createCode, expect, test } from '../support/test';

const PAGES = ['/', '/qr-codes', '/qr-codes/new', '/templates', '/bulk', '/campaigns', '/analytics', '/organization', '/branding', '/branches', '/members', '/roles', '/audit-log', '/billing', '/api-keys', '/webhooks', '/account'];

/** Opens every page of a full account. The fixtures fail the test when one logs an error. */
for (const [device, viewport] of [['computer', { width: 1360, height: 860 }], ['phone', { width: 390, height: 844 }]] as const) {
  test(`every page opens on a ${device} without errors and without scrolling sideways`, async ({ newOwner }) => {
    test.setTimeout(120_000);
    const { api, page } = await newOwner('PROFESSIONAL');
    const code = await createCode(api, 'Table menu');
    await page.setViewportSize(viewport);
    for (const path of [...PAGES, `/qr-codes/${code.id}`]) {
      await page.goto(path);
      await expect(page.getByRole('heading', { level: 1 }), path).toBeVisible();
      await page.waitForLoadState('networkidle');
      await expect(page.getByText('You don’t have access'), path).toBeHidden();
      expect(await page.evaluate(() => document.documentElement.scrollWidth), `width of ${path}`).toBeLessThanOrEqual(viewport.width);
    }
  });
}
