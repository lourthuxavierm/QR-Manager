import { defineConfig, devices } from '@playwright/test';
import { API_PORT, API_URL, MAIL_HTTP_PORT, MAIL_SMTP_PORT, PLATFORM_ADMIN, WEB_PORT, WEB_URL } from './e2e/support/settings';

if (!process.env.E2E_DATABASE) throw new Error('Set E2E_DATABASE to the connection string of an empty test database. See docs/10-testing/browser-tests.md.');

/**
 * Browser tests of the whole product: the production web build, the real API and PostgreSQL. See docs/10-testing/browser-tests.md.
 * Everything runs on its own ports, so a development server and its data are never touched.
 */
export default defineConfig({
  testDir: './e2e/tests',
  // The sign-in limit counts per address, and every test comes from this machine: one at a time.
  workers: 1,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['github'], ['list'], ['html', { open: 'never' }]] : [['list'], ['html', { open: 'never' }]],
  use: { baseURL: WEB_URL, locale: 'en-IN', timezoneId: 'Asia/Kolkata', trace: 'retain-on-failure', screenshot: 'only-on-failure' },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'], launchOptions: { executablePath: process.env.E2E_BROWSER_PATH, args: [`--host-resolver-rules=MAP example.com:80 127.0.0.1:${MAIL_HTTP_PORT}`] } } }],
  webServer: [
    { name: 'outside', command: 'node e2e/support/outside-world.mjs', url: `http://127.0.0.1:${MAIL_HTTP_PORT}/health`, env: { MAIL_SMTP_PORT: String(MAIL_SMTP_PORT), MAIL_HTTP_PORT: String(MAIL_HTTP_PORT) }, reuseExistingServer: false },
    {
      name: 'api',
      command: process.env.E2E_API_COMMAND ?? 'dotnet run -c Release --no-launch-profile',
      cwd: '../backend/QrManager.API',
      url: `${API_URL}/healthz`,
      timeout: 240_000,
      reuseExistingServer: false,
      stdout: process.env.E2E_API_LOG ? 'pipe' : 'ignore',
      env: {
        ASPNETCORE_ENVIRONMENT: 'Development',
        ASPNETCORE_URLS: `http://localhost:${API_PORT}`,
        ConnectionStrings__DefaultConnection: process.env.E2E_DATABASE,
        Database__AutoMigrate: process.env.E2E_MIGRATE ?? 'false',
        Jwt__Secret: 'e2e-only-secret-e2e-only-secret-e2e-only',
        Encryption__Key: 'e2e-only-encryption-key-e2e-only-key',
        DevAuth__Email: PLATFORM_ADMIN.email,
        DevAuth__Password: PLATFORM_ADMIN.password,
        App__RequireAdminTwoStep: 'false',
        App__ShortLinkBaseUrl: `${API_URL}/r`,
        App__WebBaseUrl: WEB_URL,
        PlatformEmail__Host: '127.0.0.1',
        PlatformEmail__Port: String(MAIL_SMTP_PORT),
        PlatformEmail__UseSsl: 'false',
        PlatformEmail__Username: '',
        PlatformEmail__Password: '',
        // Values of a local env.development must not leak into a test run.
        GoogleSignIn__ClientId: '',
        GoogleSignIn__ClientSecret: '',
        Razorpay__KeyId: '',
        Razorpay__KeySecret: '',
        Razorpay__WebhookSecret: '',
      },
    },
    { name: 'web', command: 'node e2e/support/web-server.mjs', url: `${WEB_URL}/healthz`, env: { PORT: String(WEB_PORT) }, reuseExistingServer: false },
  ],
});
