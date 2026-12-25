import { PLATFORM_ADMIN } from '../support/settings';
import { expect, signIn, test } from '../support/test';

test.describe('plan limits', () => {
  test.use({ allowConsoleErrors: true }); // the browser logs the refused request

  test('the free plan explains its limits, and a confirmed payment lifts them', async ({ newOwner, page: staff }) => {
    const { organization, page } = await newOwner();
    await page.goto('/analytics');
    await expect(page.getByText('not included in the Free plan')).toBeVisible();
    await page.goto('/billing');
    await page.getByRole('button', { name: 'Choose Business' }).click();
    await page.getByRole('button', { name: 'Create invoice' }).click();
    await expect(page.getByText('is waiting for payment')).toBeVisible();

    await staff.goto('/login');
    await signIn(staff, PLATFORM_ADMIN.email, PLATFORM_ADMIN.password);
    await expect(staff.getByRole('button', { name: 'Account menu' })).toBeVisible();
    await staff.goto('/platform/payments');
    await staff.getByRole('row', { name: organization }).getByRole('button', { name: 'Confirm payment' }).click();
    await staff.getByLabel('Bank or UPI reference').fill('UTR-1');
    await staff.getByRole('dialog').getByRole('button', { name: 'Confirm payment' }).click();
    await expect(staff.getByText('The plan is active')).toBeVisible();

    await page.goto('/analytics');
    await expect(page.getByText('not included in the Free plan')).toBeHidden();
    await expect(page.getByRole('heading', { name: 'Analytics', exact: true })).toBeVisible();
  });
});

test('a customer has no way into the platform pages', async ({ newOwner }) => {
  const { page } = await newOwner();
  await page.goto('/platform/payments');
  await expect(page.getByText('You don’t have access')).toBeVisible();
});
