import { API_URL } from '../support/settings';
import { createCode, expect, test } from '../support/test';

test('an API key reads codes, is refused elsewhere, and its use is logged', async ({ newOwner, playwright }) => {
  const { api, page } = await newOwner('PROFESSIONAL');
  await createCode(api, 'From the website');
  await page.goto('/api-keys');
  await page.getByRole('button', { name: 'New API key' }).click();
  await page.getByLabel('Name').fill('Website');
  await page.getByRole('button', { name: 'Create key' }).click();
  const secret = await page.getByLabel('API key', { exact: true }).inputValue();
  await page.getByRole('button', { name: 'I have saved it' }).click();

  const site = await playwright.request.newContext({ extraHTTPHeaders: { 'X-Api-Key': secret } });
  const codes = await site.get(`${API_URL}/api/v1/qr-codes`);
  expect(await codes.text()).toContain('From the website');
  expect((await site.get(`${API_URL}/api/v1/members`)).status()).toBe(403);
  await site.dispose();

  await expect(async () => {
    await page.reload();
    await page.getByRole('tab', { name: 'Usage' }).click();
    await expect(page.getByText('/api/v1/members').first()).toBeVisible({ timeout: 2000 });
  }).toPass({ timeout: 25_000 });
});

test('a webhook records a delivery for a new code', async ({ newOwner }) => {
  const { api, page } = await newOwner('PROFESSIONAL');
  await page.goto('/webhooks');
  await page.getByRole('button', { name: 'New webhook' }).first().click();
  const form = page.getByRole('dialog');
  // Reserved name: nothing is ever sent to a real server.
  await form.getByRole('textbox').first().fill('https://hooks.invalid/qr');
  await form.getByRole('checkbox').first().check();
  await form.getByRole('button', { name: /^(Save|Create)/ }).click();
  await expect(page.getByText('Copy your signing secret')).toBeVisible();
  await page.getByRole('button', { name: 'I have saved it' }).click();

  await createCode(api, 'Announced');
  await page.getByRole('button', { name: 'Deliveries' }).first().click();
  await expect(page.getByText('qr_code.created').first()).toBeVisible();
});
