import AxeBuilder from '@axe-core/playwright';
import { APIRequestContext, Browser, expect, Page, test } from '@playwright/test';
import { isSmall, openAdminTab, openPage, openSettings } from './navigation';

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
  await openPage(manager, 'My leave');
  const day = new Date();
  day.setDate(day.getDate() + 21 + ((8 - day.getDay()) % 7));
  await manager.getByLabel('Start date').fill(
    new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' }).format(day));
  await manager.getByLabel('Reason').fill('Own holiday');
  await manager.getByRole('button', { name: 'Send request' }).click();
  await expect(manager.getByText('Leave request sent')).toBeVisible();

  const hr = await signIn(browser, hrAdmin.username, hrAdmin.password);
  await openPage(hr, 'Leave requests');
  await hr.getByRole('row', { name: username }).getByRole('button', { name: 'Approve' }).click();
  await expect(hr.getByText('Request approved')).toBeVisible();

  await openPage(hr, 'Administration');
  await hr.getByLabel('Search username').fill(username);
  // The menu closes when the found users come
  await expect(hr.getByRole('button', { name: /^Actions for / })).toHaveCount(1);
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
  await expect(manager.getByRole('cell', { name: /(^| )Leave$/ })).toHaveCount(2);
});

test('HR invites people from a file, changes how one works, and a manager approves several requests at once', async ({ browser, request }) => {
  test.setTimeout(120_000);
  const suffix = Date.now().toString(36);
  const mina = `e2e.many.m.${suffix}`;
  const eli = `e2e.many.e.${suffix}`;
  await register(request, 'Manager', mina);
  await register(request, 'Employee', eli, mina);
  const hr = await signIn(browser, hrAdmin.username, hrAdmin.password);
  const problems: string[] = [];
  const checkDialog = async () => {
    // One dialog, and no longer fading in
    await expect(hr.getByRole('dialog')).toHaveCount(1);
    await hr.evaluate(() => Promise.allSettled(document.getAnimations().map((animation) => animation.finished)));
    await expect(hr.locator('mat-dialog-container .mat-mdc-dialog-inner-container')).toHaveCSS('opacity', '1');
    const { violations } = await new AxeBuilder({ page: hr })
      .include('mat-dialog-container').withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
    problems.push(...violations.flatMap(({ id, nodes }) => nodes.map((node) => `${id}: ${node.html.slice(0, 160)}`)));
    return hr.getByRole('dialog');
  };
  await openPage(hr, 'Administration');

  const choose = (content: string) => hr.locator('input[type=file][accept=".csv"]')
    .setInputFiles({ name: 'people.csv', mimeType: 'text/csv', buffer: Buffer.from(content) });
  await choose(`Jane ${suffix},Employee,nobody`);
  const wrong = await checkDialog();
  await expect(wrong.getByText('Manager username was not found.')).toBeVisible();
  await wrong.getByRole('button', { name: 'Close' }).click();
  await choose(`name,role,manager\nJane ${suffix},Employee,${mina}\nJoe ${suffix},Manager,`);
  await (await checkDialog()).getByRole('button', { name: 'Create invitations' }).click();
  await expect(hr.getByText('Invitations created: 2')).toBeVisible();
  await expect(hr.getByRole('cell', { name: `Jane ${suffix}` })).toBeVisible();

  await hr.getByLabel('Search username').fill(eli);
  await expect(hr.getByRole('button', { name: /^Actions for / })).toHaveCount(1);
  const open = async (item: string) => {
    await hr.getByRole('button', { name: `Actions for ${eli}` }).click();
    await hr.getByRole('menuitem', { name: item, exact: true }).click();
    return checkDialog();
  };
  const days = await open('Working days');
  await days.getByLabel('Friday').uncheck();
  await days.getByRole('button', { name: 'Save' }).click();
  await expect(hr.getByText('Working days saved')).toBeVisible();

  const employee = await signIn(browser, eli, password);
  await openPage(employee, 'My leave');
  const write = (day: Date) => new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' }).format(day);
  // A whole week, and a day of the next one
  const monday = new Date();
  monday.setDate(monday.getDate() + 21 + ((8 - monday.getDay()) % 7));
  const after = (count: number) => new Date(monday.getFullYear(), monday.getMonth(), monday.getDate() + count);
  for (const [start, end, cost] of [[0, 6, 'This costs 4 days'], [7, 7, 'This costs 1 day']] as const) {
    await employee.getByLabel('Start date').fill(write(after(start)));
    await employee.getByLabel('End date').fill(write(after(end)));
    await employee.getByLabel('Reason').fill('Family');
    await expect(employee.getByText(cost)).toBeVisible();
    await employee.getByRole('button', { name: 'Send request' }).click();
    await expect(employee.locator('app-leave-row')).toHaveCount(start === 0 ? 1 : 2);
  }

  const manager = await signIn(browser, mina, password);
  await openPage(manager, 'Team requests');
  if (isSmall(manager)) {
    // There the table has no head, and every request is a card
    await expect(manager.getByLabel(/^Select the request of /)).toHaveCount(2);
    await manager.getByLabel(/^Select the request of /).first().check();
    await manager.getByLabel(/^Select the request of /).last().check();
  } else {
    await manager.getByLabel('Select all').check();
  }
  await manager.getByRole('button', { name: 'Approve selected (2)' }).click();
  await expect(manager.getByText('2 requests approved')).toBeVisible();

  const lastDay = after(1);
  const leaving = await open('Last working day');
  await leaving.getByLabel('Last working day').fill(
    `${lastDay.getFullYear()}-${String(lastDay.getMonth() + 1).padStart(2, '0')}-${String(lastDay.getDate()).padStart(2, '0')}`);
  await leaving.getByRole('button', { name: 'Save' }).click();
  await expect(hr.getByText('Requests cancelled: 1, shortened: 1.')).toBeVisible();
  await employee.reload();
  await expect(employee.getByText(`Your last working day is ${write(lastDay)}.`)).toBeVisible();

  await (await open('Role')).getByRole('button', { name: 'Change role' }).click();
  await expect(hr.getByText('Role changed', { exact: true })).toBeVisible();

  await openAdminTab(hr, 'Rules');
  await hr.getByRole('button', { name: 'Preview' }).click();
  await (await checkDialog()).getByRole('button', { name: 'Close' }).click();

  // Signing out one device does not touch the other
  const phone = await signIn(browser, mina, password);
  await openSettings(manager);
  await manager.getByRole('dialog').getByRole('button', { name: /^Sign out / }).first().click();
  await expect(manager.getByText('Device signed out')).toBeVisible();
  await phone.goto('/manager/requests');
  await expect(phone).toHaveURL(/\/auth\/login/);
  await manager.reload();
  await expect(manager.getByRole('heading', { name: 'Team leave requests' })).toBeVisible();
  expect(problems).toEqual([]);
});

test('people join a department, get time off for overtime, and need HR for long leave, except on blocked days', async ({ browser, request }) => {
  test.setTimeout(120_000);
  const suffix = Date.now().toString(36);
  const department = `Team ${suffix}`;
  const mina = `e2e.long.m.${suffix}`;
  const eli = `e2e.long.e.${suffix}`;
  await register(request, 'Manager', mina);
  const write = (day: Date) => new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' }).format(day);
  // What a date field of the browser takes, in local time
  const iso = (day: Date) => new Intl.DateTimeFormat('sv-SE').format(day);
  const monday = new Date();
  monday.setDate(monday.getDate() + 21 + ((8 - monday.getDay()) % 7));
  const after = (count: number) => new Date(monday.getFullYear(), monday.getMonth(), monday.getDate() + count);
  const problems: string[] = [];
  const check = async (page: Page, part: string) => {
    await page.evaluate(() => Promise.allSettled(document.getAnimations().map((animation) => animation.finished)));
    const { violations } = await new AxeBuilder({ page }).include(part).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
    problems.push(...violations.flatMap(({ id, nodes }) => nodes.map((node) => `${id}: ${node.html.slice(0, 160)}`)));
  };

  const hr = await signIn(browser, hrAdmin.username, hrAdmin.password);
  await openPage(hr, 'Administration');
  await hr.getByLabel('Name of the department').fill(department);
  await hr.getByRole('button', { name: 'Add department' }).click();
  await expect(hr.locator('app-departments').getByRole('cell', { name: department }).first()).toBeVisible();
  await openAdminTab(hr, 'Rules');
  const blocked = hr.locator('app-blocked-periods');
  await blocked.getByLabel('From').fill(iso(after(21)));
  await blocked.getByLabel('To', { exact: true }).fill(iso(after(25)));
  await blocked.getByLabel('For whom').click();
  await hr.getByRole('option', { name: department }).click();
  await blocked.getByLabel('Why (employees see it)').fill('Stocktaking');
  await blocked.getByRole('button', { name: 'Block these days' }).click();
  await expect(blocked.getByRole('row', { name: department })).toBeVisible();
  // As in global.setup.ts, because it is the same for all tests
  await hr.getByLabel('HR also approves leave from (days)').fill('10');
  await hr.getByRole('button', { name: 'Save policy' }).click();
  await expect(hr.getByText('Leave policy saved')).toBeVisible();
  // Nothing outside may hear about the leave of the tests, so there is only the refused address here
  await openAdminTab(hr, 'System');
  const webhooks = hr.locator('app-webhooks');
  await webhooks.getByLabel('Name of the system').fill(department);
  await webhooks.getByLabel('Address (https)').fill('https://127.0.0.1/leave');
  await webhooks.getByRole('button', { name: 'Add webhook' }).click();
  await expect(hr.getByText('be outside of the internal network')).toBeVisible();
  await check(hr, 'app-webhooks');

  const token = (await (await request.post('/api/auth/login', { data: hrAdmin })).json()).data.accessToken as string;
  const invitation = await request.post('/api/admin/invitations', {
    headers: { Authorization: `Bearer ${token}` }, data: { role: 'Employee', managerUsername: mina, expiresInDays: 1, name: 'Eli Long' }
  });
  const employee = await (await browser.newContext()).newPage();
  await employee.goto('/auth/register');
  await employee.getByLabel('Invitation code').fill((await invitation.json()).data.code);
  await employee.getByRole('button', { name: 'Continue' }).click();
  await expect(employee.getByText('This invitation is for Eli Long.')).toBeVisible();
  await check(employee, 'mat-card');
  await employee.getByLabel('First name').fill('Eli');
  await employee.getByLabel('Last name').fill(eli);
  await employee.getByLabel('Username').fill(eli);
  await employee.getByLabel('Password').fill(password);
  await employee.getByLabel('Department').click();
  await employee.getByRole('option', { name: department }).click();
  await employee.getByRole('button', { name: 'Create account' }).click();
  await expect(employee).toHaveURL(/\/dashboard$/);

  await openPage(employee, 'My leave');
  await employee.getByLabel('Day of the overtime').fill(iso(new Date()));
  await employee.getByLabel('What the work was').fill('Release');
  await employee.getByRole('button', { name: 'Ask for time off' }).click();
  await expect(employee.getByText('Overtime sent')).toBeVisible();
  const ask = async (start: number, end: number) => {
    await employee.getByLabel('Start date').fill(write(after(start)));
    await employee.getByLabel('End date').fill(write(after(end)));
    await employee.getByLabel('Reason').fill('Long trip');
  };
  await ask(22, 23);
  await expect(employee.getByText(/^No leave is possible on .*: Stocktaking$/)).toBeVisible();
  await ask(0, 11);
  await expect(employee.getByText('This costs 10 days')).toBeVisible();
  await employee.getByRole('button', { name: 'Send request' }).click();
  await expect(employee.locator('app-leave-row')).toHaveCount(1);

  const manager = await signIn(browser, mina, password);
  await openPage(manager, 'Team requests');
  await manager.getByRole('button', { name: /^Approve the overtime of / }).click();
  await expect(manager.getByText('Overtime approved', { exact: true })).toBeVisible();
  const row = manager.getByRole('row', { name: eli });
  await row.getByRole('button', { name: /^Comments/ }).click();
  await expect(manager.locator('mat-dialog-container .mat-mdc-dialog-inner-container')).toHaveCSS('opacity', '1');
  await manager.getByLabel('Your comment').fill('Who takes over?');
  await manager.getByRole('button', { name: 'Send comment' }).click();
  await expect(manager.getByRole('dialog').locator('article')).toContainText('Who takes over?');
  await check(manager, 'mat-dialog-container');
  await manager.getByRole('dialog').getByRole('button', { name: 'Close' }).click();
  await row.getByRole('button', { name: 'Approve' }).click();
  await expect(manager.getByText('Request approved')).toBeVisible();

  await employee.reload();
  await expect(employee.getByText('The manager approved it. Waiting for HR.')).toBeVisible();
  await expect(employee.getByText('Days left: 1. Take them as compensatory leave.')).toBeVisible();
  await employee.getByRole('button', { name: 'Comments (1)' }).click();
  await expect(employee.getByRole('dialog')).toContainText('Who takes over?');
  await employee.getByRole('dialog').getByRole('button', { name: 'Close' }).click();

  await openPage(hr, 'Leave requests');
  await hr.getByRole('row', { name: eli }).getByRole('button', { name: 'Approve' }).click();
  await expect(hr.getByText('Request approved')).toBeVisible();
  await employee.reload();
  await expect(employee.locator('app-leave-row').getByText('Approved')).toBeVisible();

  await openSettings(employee);
  const download = employee.waitForEvent('download');
  await employee.getByRole('button', { name: 'Download my data' }).click();
  expect((await download).suggestedFilename()).toMatch(/\.zip$/);
  expect(problems).toEqual([]);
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
    for (const path of ['/dashboard', '/admin/users', '/admin/users/rules', '/admin/users/reports', '/admin/users/system', '/admin/leave']) {
      await check(hr, path);
    }
    expect(problems).toEqual([]);
  });
}
