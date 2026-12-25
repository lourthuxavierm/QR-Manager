import { emailedLink } from '../support/api';
import { PASSWORD } from '../support/settings';
import { createCode, expect, test, unique } from '../support/test';

test('an invited person joins and sees only what the role allows', async ({ newOwner, page: guest }) => {
  const { api, organization, page } = await newOwner('PROFESSIONAL');
  await createCode(api, 'Shop window');
  await page.goto('/roles');
  await page.getByRole('button', { name: 'New role' }).click();
  await page.getByLabel('Name').fill('Viewer');
  await page.getByLabel('qr.view').check();
  await page.getByRole('button', { name: 'Save', exact: true }).click();
  await expect(page.getByText('Role saved.')).toBeVisible();

  const email = `${unique('meena')}@example.com`;
  await page.goto('/members');
  await page.getByRole('button', { name: 'Invite member' }).click();
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Role').click();
  await page.getByRole('option', { name: 'Viewer' }).click();
  await page.getByRole('button', { name: 'Send invitation' }).click();
  await expect(page.getByText('Invitation sent.')).toBeVisible();

  await guest.goto(await emailedLink(guest.request, email, '/accept-invite'));
  await expect(guest.getByRole('heading', { name: `Join ${organization}` })).toBeVisible();
  await guest.getByLabel('Your name').fill('Meena');
  await guest.getByLabel('Password').fill(PASSWORD);
  await guest.getByRole('button', { name: 'Join' }).click();
  await guest.getByRole('link', { name: 'My QR codes' }).click();
  await guest.getByRole('link', { name: 'Shop window' }).click();
  await expect(guest.getByRole('heading', { name: 'Shop window' })).toBeVisible();
  await expect(guest.getByRole('button', { name: 'Pause' })).toBeHidden();
  await expect(guest.getByRole('link', { name: 'Billing' })).toBeHidden();
  await guest.goto('/billing');
  await expect(guest.getByText('You don’t have access')).toBeVisible();
});

test.describe('another organization', () => {
  test.use({ allowConsoleErrors: true }); // the refused request is an error in the console

  test('cannot open a code by its address', async ({ newOwner }) => {
    const asha = await newOwner('BUSINESS');
    const code = await createCode(asha.api, 'Private menu');
    const ravi = await newOwner('BUSINESS');
    await ravi.page.goto(`/qr-codes/${code.id}`);
    await expect(ravi.page.getByText('QR code not found.')).toBeVisible();
    await expect(ravi.page.getByText('Private menu')).toBeHidden();
    await ravi.page.goto('/qr-codes');
    await expect(ravi.page.getByText('No QR codes yet')).toBeVisible();
  });
});

test('changes show in the audit log', async ({ newOwner }) => {
  const { api, page } = await newOwner('PROFESSIONAL');
  await createCode(api, 'Logged code');
  await page.goto('/audit-log');
  await expect(page.getByText('QR code created').first()).toBeVisible();
});
