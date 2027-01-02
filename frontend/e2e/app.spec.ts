import { APIRequestContext, expect, test } from '@playwright/test';
import { openAdminTab, openPage } from './navigation';

const hrAdmin = {
  username: process.env['E2E_ADMIN_USER'] ?? 'hradmin',
  password: process.env['E2E_ADMIN_PASSWORD'] ?? 'Admin@123'
};

async function adminHeaders(request: APIRequestContext): Promise<Record<string, string>> {
  const login = await request.post('/api/auth/login', { data: hrAdmin });
  return { Authorization: `Bearer ${(await login.json()).data.accessToken}` };
}

test('a draft waits until the employee sends it', async ({ page, request }) => {
  const username = `e2e.draft.${Date.now().toString(36)}`;
  const invitation = await request.post('/api/admin/invitations', {
    headers: await adminHeaders(request), data: { role: 'Employee', expiresInDays: 1 }
  });
  const registered = await request.post('/api/auth/register', {
    data: {
      username, password: 'Blue-Kettle-42', role: 'Employee', registerKey: (await invitation.json()).data.code,
      firstName: 'Dora', lastName: 'Draft', department: 'Platform'
    }
  });
  expect(registered.ok()).toBeTruthy();
  await page.goto('/auth/login');
  await page.getByLabel('Username').fill(username);
  await page.getByLabel('Password').fill('Blue-Kettle-42');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/dashboard$/);

  await openPage(page, 'My leave');
  const monday = new Date();
  monday.setDate(monday.getDate() + 21 + ((8 - monday.getDay()) % 7));
  const day = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' }).format(monday);
  await page.getByLabel('Start date').fill(day);
  await page.getByLabel('Reason').fill('Perhaps a trip');
  await page.getByRole('button', { name: 'Save as draft' }).click();
  await expect(page.getByText('Draft saved')).toBeVisible();
  await expect(page.locator('app-leave-row')).toHaveCount(0);

  await page.reload();
  const draft = page.locator('.drafts li');
  await expect(draft).toContainText('Perhaps a trip');
  await draft.getByRole('button', { name: 'Open' }).click();
  await expect(page.getByLabel('Start date')).toHaveValue(day);
  await page.getByRole('button', { name: 'Send request' }).click();
  await expect(page.locator('app-leave-row')).toHaveCount(1);
  await expect(draft).toHaveCount(0);
});

test('another system reads leave with a key, until HR deletes it', async ({ page, request }) => {
  const name = `Payroll ${Date.now().toString(36)}`;
  await page.goto('/auth/login');
  await page.getByLabel('Username').fill(hrAdmin.username);
  await page.getByLabel('Password').fill(hrAdmin.password);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/dashboard$/);

  await openAdminTab(page, 'System');
  const card = page.locator('app-api-keys');
  await card.getByLabel('Name of the system').fill(name);
  await card.getByRole('button', { name: 'Add key' }).click();
  await expect(card.getByRole('row', { name })).toBeVisible();
  const key = (await card.locator('.secret code').textContent())!.trim();
  const read = () => request.get('/api/integration/leave', {
    headers: { 'X-Api-Key': key }, params: { from: '2027-01-01', to: '2027-01-31' }
  });
  expect((await read()).status()).toBe(200);
  expect((await request.get('/api/admin/users', { headers: { 'X-Api-Key': key } })).status()).toBe(401);

  await card.getByRole('row', { name }).getByRole('button', { name: /^Delete/ }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Delete' }).click();
  await expect(page.getByText('Key deleted')).toBeVisible();
  expect((await read()).status()).toBe(401);
});

test('the app can be installed, and says when it is offline', async ({ page, context, request, browserName }) => {
  const manifest = await (await request.get('/manifest.json')).json();
  for (const { src } of manifest.icons) {
    const icon = await request.get(src);
    expect(icon.headers()['content-type']).toBe('image/png');
  }

  await page.goto('/auth/login');
  await page.evaluate(() => navigator.serviceWorker.ready.then(() => undefined));
  // Playwright cannot take the connection away from a service worker of the other browsers
  test.skip(browserName !== 'chromium', 'The offline page is tested in Chromium');
  await expect.poll(() => page.evaluate(() => navigator.serviceWorker.controller !== null)).toBe(true);
  await context.setOffline(true);
  await page.goto('/dashboard');
  await expect(page.getByRole('heading', { name: 'You are offline' })).toBeVisible();
  expect(await page.getByRole('img').or(page.locator('img')).first().evaluate((image: HTMLImageElement) => image.naturalWidth)).toBe(192);

  await context.setOffline(false);
  await page.getByRole('link', { name: 'Try again' }).click();
  await expect(page.getByLabel('Username')).toBeVisible();
});

test('the service worker shows a push message', async ({ page, context, browserName }) => {
  test.skip(browserName !== 'chromium', 'Only Chromium lets a test deliver one');
  await context.grantPermissions(['notifications']);
  await page.goto('/auth/login');
  await page.evaluate(() => navigator.serviceWorker.ready.then(() => undefined));
  // A browser without a window shows none, so this looks at what it is asked for
  const worker = context.serviceWorkers()[0];
  await worker.evaluate(() => {
    const scope = globalThis as unknown as { shown: unknown[]; registration: ServiceWorkerRegistration };
    scope.shown = [];
    scope.registration.showNotification = async (title, options) => void scope.shown.push({ title, body: options?.body, tag: options?.tag });
  });
  const devTools = await context.newCDPSession(page);
  const registrationId = new Promise<string>((resolve) =>
    devTools.on('ServiceWorker.workerRegistrationUpdated', ({ registrations }) => registrations[0] && resolve(registrations[0].registrationId)));
  await devTools.send('ServiceWorker.enable');
  await devTools.send('ServiceWorker.deliverPushMessage', {
    origin: new URL(page.url()).origin,
    registrationId: await registrationId,
    data: JSON.stringify({ id: '1', title: 'Leave Management', body: 'There is news', lang: 'en' })
  });
  const shown = () => worker.evaluate(() => (globalThis as unknown as { shown: unknown[] }).shown);
  await expect.poll(shown).toEqual([{ title: 'Leave Management', body: 'There is news', tag: '1' }]);
});
