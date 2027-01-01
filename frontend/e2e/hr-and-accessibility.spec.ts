import AxeBuilder from '@axe-core/playwright';
import { APIRequestContext, Browser, expect, Page, test } from '@playwright/test';

const hrAdmin = {
  username: process.env['E2E_ADMIN_USER'] ?? 'hradmin',
  password: process.env['E2E_ADMIN_PASSWORD'] ?? 'Admin@123'
};
const password = 'Blue-Kettle-42';

async function register(request: APIRequestContext, role: 'Manager' | 'Employee', username: string, managerUsername?: string): Promise<void> {
  const token = (await (await request.post('/api/auth/login', { data: hrAdmin })).json()).data.accessToken as string;
  const invitation = await request.post('/api/admin/invitations', {
    headers: { Authorization: `Bearer ${token}` },
    data: { role, managerUsername: managerUsername ?? null, expiresInDays: 1 }
  });
  const registered = await request.post('/api/auth/register', {
    data: {
      username, password, role, registerKey: (await invitation.json()).data.code,
      firstName: role, lastName: username, department: 'Platform'
    }
  });
  expect(registered.ok()).toBeTruthy();
}

async function signIn(browser: Browser, username: string, secret: string, colorScheme: 'light' | 'dark' = 'light'): Promise<Page> {
  const page = await (await browser.newContext({ colorScheme })).newPage();
  await page.goto('/auth/login');
  await page.getByLabel('Username').fill(username);
  await page.getByLabel('Password').fill(secret);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/dashboard$/);
  return page;
}

test('HR approves the leave of a manager, and enters leave for them', async ({ browser, request }) => {
  const username = `e2e.own.${Date.now().toString(36)}`;
  await register(request, 'Manager', username);

  const manager = await signIn(browser, username, password);
  await manager.getByRole('link', { name: 'My leave' }).click();
  const day = new Date();
  day.setDate(day.getDate() + 21 + ((8 - day.getDay()) % 7));
  await manager.getByLabel('Start date').fill(
    new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' }).format(day));
  await manager.getByLabel('Reason').fill('Own holiday');
  await manager.getByRole('button', { name: 'Send request' }).click();
  await expect(manager.getByText('Leave request sent')).toBeVisible();

  const hr = await signIn(browser, hrAdmin.username, hrAdmin.password);
  await hr.getByRole('link', { name: 'Leave requests' }).click();
  await hr.getByRole('row', { name: username }).getByRole('button', { name: 'Approve' }).click();
  await expect(hr.getByText('Request approved')).toBeVisible();

  await hr.getByRole('link', { name: 'Users', exact: true }).click();
  await hr.getByLabel('Search username').fill(username);
  await hr.getByRole('button', { name: `Actions for ${username}` }).click();
  await hr.getByRole('menuitem', { name: 'Enter leave' }).click();
  await hr.getByRole('dialog').getByLabel('Reason').fill('Called in sick');
  await hr.getByRole('dialog').getByLabel('Start date').fill(
    new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' }).format(day.setDate(day.getDate() + 1)));
  await hr.getByRole('dialog').getByLabel('End date').fill(
    new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' }).format(day));
  await hr.getByRole('dialog').getByRole('button', { name: 'Enter leave' }).click();
  await expect(hr.getByText('Leave entered')).toBeVisible();

  await manager.reload();
  await expect(manager.locator('app-leave-row').getByText('Approved')).toHaveCount(2);
  await expect(manager.getByText('Entered by HR')).toBeVisible();
  await manager.getByRole('link', { name: 'Leave balance history' }).click();
  await expect(manager.getByRole('cell', { name: 'Leave', exact: true })).toHaveCount(2);
});

for (const colorScheme of ['light', 'dark'] as const) {
  test(`all pages pass the accessibility rules of WCAG 2.1 AA, ${colorScheme}`, async ({ browser, request }) => {
    test.setTimeout(120_000);
    const suffix = `${colorScheme}.${Date.now().toString(36)}`;
    await register(request, 'Manager', `e2e.a11y.m.${suffix}`);
    await register(request, 'Employee', `e2e.a11y.e.${suffix}`, `e2e.a11y.m.${suffix}`);

    const problems: string[] = [];
    const check = async (page: Page, path: string) => {
      await page.goto(path);
      await expect(page.getByRole('heading').first()).toBeVisible();
      await expect(page.locator('app-skeleton')).toHaveCount(0);
      // Colors that are still fading in would count as too weak
      await page.evaluate(() => Promise.allSettled(document.getAnimations().map((animation) => animation.finished)));
      const { violations } = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
      problems.push(...violations.flatMap(({ id, nodes }) => nodes.map((node) => `${path} ${id}: ${node.html.slice(0, 160)}`)));
    };

    const guest = await (await browser.newContext({ colorScheme })).newPage();
    for (const path of ['/auth/login', '/auth/register', '/auth/forgot-password']) {
      await check(guest, path);
    }
    const employee = await signIn(browser, `e2e.a11y.e.${suffix}`, password, colorScheme);
    for (const path of ['/dashboard', '/employee/leave', '/leave/history', '/team/calendar']) {
      await check(employee, path);
    }
    const manager = await signIn(browser, `e2e.a11y.m.${suffix}`, password, colorScheme);
    for (const path of ['/dashboard', '/manager/requests']) {
      await check(manager, path);
    }
    const hr = await signIn(browser, hrAdmin.username, hrAdmin.password, colorScheme);
    for (const path of ['/dashboard', '/admin/users', '/admin/leave']) {
      await check(hr, path);
    }
    expect(problems).toEqual([]);
  });
}
