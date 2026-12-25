import { decode, download } from '../support/qr';
import { createCode, expect, test } from '../support/test';

test('a static UPI code is made on the free plan and its image opens the payment', async ({ newOwner }) => {
  const { page } = await newOwner();
  await page.goto('/qr-codes/new');
  await page.getByRole('radio', { name: /UPI/ }).click();
  await page.getByLabel('UPI ID').fill('shop@okbank');
  await page.getByLabel('Payee name').fill('Asha Stores');
  await page.getByLabel('Name').last().fill('Counter payment');
  await page.locator('form').getByRole('button', { name: 'Create QR code' }).click();
  await expect(page).toHaveURL(/\/qr-codes\/\d+$/);

  const png = await download(page, 'PNG');
  expect(png.name).toMatch(/\.png$/);
  const read = new URL(decode(png.bytes)!);
  expect(read.protocol).toBe('upi:');
  expect([read.searchParams.get('pa'), read.searchParams.get('pn')]).toEqual(['shop@okbank', 'Asha Stores']);
  expect((await download(page, 'SVG')).bytes.toString()).toContain('<svg');
});

test('a printed dynamic code keeps working while its destination changes, and its scans are counted', async ({ newOwner, visitor }) => {
  const { page } = await newOwner('BUSINESS');
  await page.goto('/qr-codes/new');
  await page.getByRole('textbox', { name: 'Link' }).fill('http://example.com/menu');
  await page.getByRole('radio', { name: /Dynamic/ }).check();
  await page.getByLabel('Name').last().fill('Table menu');
  await page.locator('form').getByRole('button', { name: 'Create QR code' }).click();
  await expect(page).toHaveURL(/\/qr-codes\/\d+$/);
  const printed = decode((await download(page, 'PNG')).bytes)!;
  expect(printed).toMatch(/^http:\/\/localhost:5380\/r\/\w{8}$/);

  const phone = await visitor();
  await phone.goto(printed);
  await expect(phone.getByText('Arrived at example.com/menu')).toBeVisible();

  await page.getByRole('textbox', { name: 'Link' }).fill('http://example.com/new-menu');
  await page.getByLabel('Reason (optional)').fill('Winter menu');
  await page.getByRole('button', { name: 'Change destination' }).click();
  await expect(page.getByText('Destination changed')).toBeVisible();
  await phone.goto(printed);
  await expect(phone.getByText('Arrived at example.com/new-menu')).toBeVisible();

  await page.getByRole('button', { name: 'Pause' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Pause' }).click();
  await expect(page.getByRole('button', { name: 'Activate' })).toBeVisible();
  await phone.goto(printed);
  await expect(phone.getByRole('heading', { name: 'This QR code is paused' })).toBeVisible();

  // Scans are written a moment later. The paused one doesn't count.
  await expect(async () => {
    await page.reload();
    await page.getByRole('tab', { name: 'Analytics' }).click();
    await expect(page.getByText('Operating systems')).toBeVisible();
    await expect(page.locator('main')).toContainText(/Scans\s*2(?!\d)/i, { timeout: 1000 });
  }).toPass({ timeout: 20_000 });
});

test('a password and a visitor rule decide where a scan goes', async ({ newOwner, visitor }) => {
  const { api, page } = await newOwner('BUSINESS');
  const code = await createCode(api, 'Members menu');
  await page.goto(`/qr-codes/${code.id}`);
  await page.getByRole('tab', { name: 'Rules' }).click();
  await page.getByRole('button', { name: 'Add rule' }).click();
  await page.getByLabel('Name').fill('Phones');
  await page.getByLabel('Opens this link').fill('http://example.com/app');
  await page.getByLabel('Is any of').click();
  await page.getByRole('option', { name: 'Phone' }).click();
  await page.keyboard.press('Escape');
  await page.getByRole('button', { name: 'Save', exact: true }).click();
  await expect(page.getByText('Opens http://example.com/app')).toBeVisible();

  const phone = await visitor({ userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1' });
  const computer = await visitor({ userAgent: 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36' });
  await phone.goto(code.shortUrl);
  await expect(phone.getByText('Arrived at example.com/app')).toBeVisible();
  await computer.goto(code.shortUrl);
  await expect(computer.getByText('Arrived at example.com/menu')).toBeVisible();

  await page.locator('input[type=password]').first().fill('open sesame 42');
  await page.getByRole('button', { name: 'Add password' }).click();
  await expect(page.getByText('Password settings saved.')).toBeVisible();
  await computer.goto(code.shortUrl);
  await expect(computer.getByRole('heading', { name: 'This link has a password' })).toBeVisible();
  expect(await computer.content()).not.toContain('example.com/menu');
  await computer.getByLabel('Password').fill('wrong password');
  await computer.getByRole('button', { name: 'Open link' }).click();
  await expect(computer.getByText("That password isn't right")).toBeVisible();
  await computer.getByLabel('Password').fill('open sesame 42');
  await computer.getByRole('button', { name: 'Open link' }).click();
  await expect(computer.getByText('Arrived at example.com/menu')).toBeVisible();
});

test('a CSV file makes many codes, and its bad rows are explained', async ({ newOwner }) => {
  const { page } = await newOwner('PROFESSIONAL');
  await page.goto('/bulk');
  const buffer = Buffer.from('name,url,mode\nTable 1,https://example.com/1,static\nTable 2,ftp://bad,static\nTable 3,example.com/3,dynamic');
  await page.locator('input[type=file]').setInputFiles({ name: 'tables.csv', mimeType: 'text/csv', buffer });
  await expect(page.getByText('2 of 3 rows')).toBeVisible();
  await page.getByRole('button', { name: 'Create 2 QR codes' }).click();
  await expect(page.getByText('QR codes created')).toBeVisible();

  await page.goto('/qr-codes');
  await expect(page.getByRole('link', { name: 'Table 1' })).toBeVisible();
  await page.getByLabel('Search by name or short link').fill('table 3');
  await expect(page.getByRole('link', { name: 'Table 1' })).toBeHidden();
  await expect(page.getByRole('link', { name: 'Table 3' })).toBeVisible();
});
