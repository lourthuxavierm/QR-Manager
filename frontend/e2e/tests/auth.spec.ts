import { emailedLink } from '../support/api';
import { PASSWORD } from '../support/settings';
import { expect, signIn, test, unique } from '../support/test';
import { totp } from '../support/totp';

test('a new customer signs up with the emailed link', async ({ page }) => {
  const email = `${unique('ravi')}@example.com`;
  await page.goto('/signup');
  await page.getByLabel('Your name').fill('Ravi Das');
  await page.getByLabel('Business name').fill('Ravi Traders');
  await page.getByLabel('Email').fill(email);
  await page.getByRole('button', { name: 'Continue', exact: true }).click();
  await expect(page.getByText('Check your email')).toBeVisible();

  await page.goto(await emailedLink(page.request, email, '/signup/confirm'));
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Create account' }).click();
  await expect(page.getByText('Create your first QR code')).toBeVisible();
});

test('a protected page asks for sign-in, returns there, and keeps the session until sign-out', async ({ newOwner, browser }) => {
  const { email } = await newOwner();
  const page = await (await browser.newContext({ baseURL: test.info().project.use.baseURL })).newPage();
  await page.goto('/billing');
  await expect(page).toHaveURL(/\/login\?next=%2Fbilling$/);
  await signIn(page, email);
  await expect(page).toHaveURL(/\/billing$/);
  await expect(page.getByRole('heading', { name: 'Billing', exact: true })).toBeVisible();

  await page.reload();
  await expect(page.getByRole('heading', { name: 'Billing', exact: true })).toBeVisible();

  await page.getByRole('button', { name: 'Account menu' }).click();
  await page.getByRole('menuitem', { name: 'Sign out' }).click();
  await expect(page).toHaveURL(/\/login/);
  await page.goto('/billing');
  await expect(page).toHaveURL(/\/login/);
  await page.context().close();
});

test('reloading before the answer arrived does not sign anyone out', async ({ newOwner }) => {
  const { page } = await newOwner();
  await page.goto('/billing');
  await expect(page.getByRole('heading', { name: 'Free plan' })).toBeVisible();
  await page.waitForLoadState('networkidle');
  // The browser still has the old cookie when the answer with the new one is lost.
  const before = await page.context().cookies();
  await page.reload();
  await expect(page.getByRole('heading', { name: 'Free plan' })).toBeVisible();
  await page.waitForLoadState('networkidle');
  expect(await page.context().cookies()).not.toEqual(before);
  await page.context().addCookies(before);
  await page.reload();
  await expect(page.getByRole('heading', { name: 'Free plan' })).toBeVisible();
});

test.describe('with errors on purpose', () => {
  test.use({ allowConsoleErrors: true });

  test('a wrong password is refused, and a reset link sets a new one', async ({ page, newOwner }) => {
    const { email } = await newOwner();
    await page.goto('/login');
    await signIn(page, email, 'not-the-password');
    await expect(page.getByText('The email or password is wrong.')).toBeVisible();
    await expect(page).toHaveURL(/\/login/);

    await page.goto('/forgot-password');
    await page.getByLabel('Email').fill(email);
    await page.getByRole('button', { name: 'Send link' }).click();
    await expect(page.getByText('Check your email')).toBeVisible();
    await page.goto(await emailedLink(page.request, email, '/reset-password'));
    await page.getByLabel('New password').fill('a-brand-new-password');
    await page.getByRole('button', { name: 'Change password' }).click();

    await page.goto('/login');
    await signIn(page, email, 'a-brand-new-password');
    await expect(page.getByRole('button', { name: 'Account menu' })).toBeVisible();
  });

  test('two-step verification asks for a code before it gives a session', async ({ page, newOwner }) => {
    const owner = await newOwner();
    await owner.page.goto('/account');
    await owner.page.getByRole('button', { name: 'Turn on', exact: true }).click();
    await owner.page.getByRole('dialog').getByLabel('Password').fill(PASSWORD);
    await owner.page.getByRole('dialog').getByRole('button', { name: 'Continue' }).click();
    await expect(owner.page.getByText('Scan this code with')).toBeVisible();
    const key = (await owner.page.locator('main').innerText()).match(/(?:[A-Z2-7]{4}\s?){8}/)![0];
    await owner.page.getByRole('textbox', { name: /code/i }).fill(totp(key));
    await owner.page.keyboard.press('Enter');
    await expect(owner.page.getByText('Two-step verification is on.')).toBeVisible();

    await page.goto('/login');
    await signIn(page, owner.email);
    const code = page.getByRole('textbox', { name: 'Code' });
    await expect(code).toBeVisible();
    expect((await page.context().cookies()).filter((c) => c.value && c.name.includes('refresh'))).toEqual([]);
    await code.fill('000000');
    await page.keyboard.press('Enter');
    await expect(page.getByText('The code is wrong')).toBeVisible();
    await expect(code).toHaveValue(''); // the page clears a wrong code
    // The code of the setup can't be used twice, so take the next one.
    await code.fill(totp(key, Date.now() + 30_000));
    await page.keyboard.press('Enter');
    await expect(page.getByRole('button', { name: 'Account menu' })).toBeVisible();
  });
});
