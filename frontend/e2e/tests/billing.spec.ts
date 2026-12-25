import { emailedLink } from '../support/api';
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

test('the platform team assigns Enterprise at an agreed price, and its features work after the payment', async ({ newOwner, page: staff }) => {
  const { organization, email, page } = await newOwner();
  await staff.goto('/login');
  await signIn(staff, PLATFORM_ADMIN.email, PLATFORM_ADMIN.password);
  await expect(staff.getByRole('button', { name: 'Account menu' })).toBeVisible();
  await staff.goto('/platform/customers');
  await staff.getByLabel('Search by name or owner email').fill(email);
  const row = staff.getByRole('row', { name: organization });
  const assign = async (price: string) => {
    await row.getByRole('button', { name: 'Assign plan' }).click();
    const form = staff.getByRole('dialog');
    await expect(form.getByRole('combobox', { name: 'Plan' })).toHaveText('Enterprise');
    await form.getByLabel('Agreed price').fill(price);
    await form.getByLabel('End date').fill(`${new Date().getFullYear() + 1}-12-31`);
    await form.getByRole('button', { name: 'Create invoice' }).click();
    await expect(form).toBeHidden();
  };

  // A wrong price can be taken back.
  await assign('2500');
  await expect(row).toContainText('₹2,500');
  await row.getByRole('button', { name: 'Cancel invoice' }).click();
  await staff.getByRole('dialog').getByRole('button', { name: 'Cancel invoice' }).click();
  await expect(row.getByRole('button', { name: 'Assign plan' })).toBeVisible();
  await assign('25000');

  await page.goto(await emailedLink(page.request, email, '/billing'));
  await expect(page.getByText('₹25,000 is waiting for payment')).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Free plan' })).toBeVisible();

  await staff.goto('/platform/payments');
  await staff.getByRole('row', { name: organization }).getByRole('button', { name: 'Confirm payment' }).click();
  await staff.getByLabel('Bank or UPI reference').fill('UTR-2');
  await staff.getByRole('dialog').getByRole('button', { name: 'Confirm payment' }).click();
  await expect(staff.getByText('The plan is active')).toBeVisible();

  await page.goto('/billing');
  await expect(page.getByRole('heading', { name: 'Enterprise plan' })).toBeVisible();
  await expect(page.getByText(/Paid until 31 Dec/)).toBeVisible();
  await page.goto('/branding');
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  await expect(page.getByText('not included in the')).toBeHidden();
});

test('a customer has no way into the platform pages', async ({ newOwner }) => {
  const { page } = await newOwner();
  for (const path of ['/platform/payments', '/platform/customers']) {
    await page.goto(path);
    await expect(page.getByText('You don’t have access')).toBeVisible();
    await page.waitForLoadState('networkidle');
  }
});
