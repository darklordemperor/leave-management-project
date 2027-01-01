import { createHmac } from 'node:crypto';
import { stat } from 'node:fs/promises';
import { expect, test } from '@playwright/test';

const hrAdmin = {
  username: process.env['E2E_ADMIN_USER'] ?? 'hradmin',
  password: process.env['E2E_ADMIN_PASSWORD'] ?? 'Admin@123'
};

/** A Monday, because leave on a weekend costs nothing. Written like the date fields show it. */
function mondayInThreeWeeks(): string {
  const day = new Date();
  day.setDate(day.getDate() + 21 + ((8 - day.getDay()) % 7));
  return new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' }).format(day);
}

/** As the API wants it. Not toISOString, which is the day before for who is east of Greenwich after midnight. */
function isoDate(day: Date): string {
  return new Intl.DateTimeFormat('sv-SE').format(day);
}

/** What an authenticator app shows for the key, now or some steps of 30 seconds later. */
function codeOfApp(key: string, stepsLater = 0): string {
  const bits = [...key].map((c) => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(c).toString(2).padStart(5, '0')).join('');
  const secret = Buffer.from((bits.match(/.{8}/g) ?? []).map((byte) => parseInt(byte, 2)));
  const counter = Buffer.alloc(8);
  counter.writeBigInt64BE(BigInt(Math.floor(Date.now() / 30_000) + stepsLater));
  const hash = createHmac('sha1', secret).update(counter).digest();
  return String((hash.readUInt32BE(hash[19] & 15) & 0x7fffffff) % 1_000_000).padStart(6, '0');
}

test.describe('Leave Management full-stack workflow', () => {
  test('HRAdmin issues invitations, Employee submits and edits leave, Manager approves, and Activity Log records it', async ({
    browser,
    request
  }) => {
    const suffix = Date.now().toString(36);
    const managerUsername = `e2e.mgr.${suffix}`;
    const employeeUsername = `e2e.emp.${suffix}`;

    // 1. HRAdmin logs in and creates single-use invitations via API
    const adminLogin = await request.post('/api/auth/login', { data: hrAdmin });
    expect(adminLogin.ok()).toBeTruthy();
    const adminToken = (await adminLogin.json()).data.accessToken as string;

    const mgrInviteRes = await request.post('/api/admin/invitations', {
      headers: { Authorization: `Bearer ${adminToken}` },
      data: { role: 'Manager', expiresInDays: 1 }
    });
    expect(mgrInviteRes.ok()).toBeTruthy();
    const mgrInviteCode = (await mgrInviteRes.json()).data.code as string;

    // 2. Register Manager via UI
    const managerContext = await browser.newContext();
    const managerPage = await managerContext.newPage();
    await managerPage.goto('/auth/register');
    await managerPage.getByLabel('Invitation code').fill(mgrInviteCode);
    await managerPage.getByRole('button', { name: 'Continue' }).click();
    await expect(managerPage.getByText('You join as: Manager')).toBeVisible();
    await managerPage.getByLabel('First name').fill('Mina');
    await managerPage.getByLabel('Last name').fill('Manager');
    await managerPage.getByLabel('Username', { exact: true }).fill(managerUsername);
    await managerPage.getByLabel('Password').fill('Blue-Kettle-42');
    await managerPage.getByLabel('Department').click();
    await managerPage.getByRole('option', { name: 'Engineering' }).click();
    await managerPage.getByRole('button', { name: 'Create account' }).click();
    await expect(managerPage).toHaveURL(/\/dashboard$/);

    // 3. HRAdmin creates Employee invitation pre-assigned to Manager
    const empInviteRes = await request.post('/api/admin/invitations', {
      headers: { Authorization: `Bearer ${adminToken}` },
      data: { role: 'Employee', managerUsername, expiresInDays: 1 }
    });
    expect(empInviteRes.ok()).toBeTruthy();
    const empInviteCode = (await empInviteRes.json()).data.code as string;

    // 4. Register Employee via UI and submit a leave request
    const employeeContext = await browser.newContext();
    const employeePage = await employeeContext.newPage();
    await employeePage.goto('/auth/register');
    await employeePage.getByLabel('Invitation code').fill(empInviteCode);
    await employeePage.getByRole('button', { name: 'Continue' }).click();
    await employeePage.getByLabel('First name').fill('Eli');
    await employeePage.getByLabel('Last name').fill('Employee');
    await employeePage.getByLabel('Username', { exact: true }).fill(employeeUsername);
    await employeePage.getByLabel('Password').fill('Blue-Kettle-42');
    await employeePage.getByLabel('Department').click();
    await employeePage.getByRole('option', { name: 'Engineering' }).click();
    await employeePage.getByRole('button', { name: 'Create account' }).click();
    await expect(employeePage).toHaveURL(/\/dashboard$/);

    await employeePage.goto('/employee/leave');
    await employeePage.getByLabel('Start date').fill(mondayInThreeWeeks());
    await employeePage.getByLabel('Reason').fill('Family trip');
    await employeePage.getByRole('button', { name: 'Send request' }).click();
    await expect(employeePage.getByText('Leave request sent')).toBeVisible();

    // Close to the limit, so this fails when Nginx allows less than the API
    const pdf = Buffer.alloc(4_900_000, ' ');
    pdf.write('%PDF-1.7\n');
    await employeePage.getByRole('button', { name: 'Files (0)' }).click();
    await employeePage.locator('input[type=file]').setInputFiles({ name: 'ticket.pdf', mimeType: 'application/pdf', buffer: pdf });
    await expect(employeePage.getByText('Attached ticket.pdf')).toBeVisible();
    await employeePage.getByRole('dialog').getByRole('button', { name: 'Close' }).click();
    await expect(employeePage.getByRole('button', { name: 'Files (1)' })).toBeVisible();

    // 5. Manager approves the pending request
    await managerPage.goto('/manager/requests');
    await expect(managerPage.getByText('Family trip')).toBeVisible();
    await managerPage.getByRole('button', { name: 'Files (1)' }).click();
    // Several times, because the backends take turns and all of them need the file
    for (let i = 0; i < 4; i++) {
      const download = managerPage.waitForEvent('download');
      await managerPage.getByRole('button', { name: 'Download ticket.pdf' }).click();
      const { size } = await stat(await (await download).path());
      expect(size).toBe(pdf.length);
    }
    await managerPage.getByRole('dialog').getByRole('button', { name: 'Close' }).click();
    await managerPage.getByRole('button', { name: 'Approve' }).first().click();
    await expect(managerPage.getByText('Request approved')).toBeVisible();

    // 6. Verify HRAdmin sees the audit trail
    const adminContext = await browser.newContext();
    const adminPage = await adminContext.newPage();
    await adminPage.goto('/auth/login');
    await adminPage.getByLabel('Username').fill(hrAdmin.username);
    await adminPage.getByLabel('Password').fill(hrAdmin.password);
    await adminPage.getByRole('button', { name: 'Sign in' }).click();
    await expect(adminPage).toHaveURL(/\/dashboard$/);
    await adminPage.goto('/admin/users');
    await expect(adminPage.getByRole('cell', { name: employeeUsername }).first()).toBeVisible();
    await expect(adminPage.getByRole('cell', { name: 'Leave Approved' }).first()).toBeVisible();

    await managerContext.close();
    await employeeContext.close();
    await adminContext.close();
  });

  test('an employee gets approved leave cancelled, and resets a forgotten password by email', async ({ browser, request }) => {
    const suffix = Date.now().toString(36);
    const managerUsername = `e2e.can.mgr.${suffix}`;
    const employeeUsername = `e2e.can.emp.${suffix}`;
    const address = `${employeeUsername}@example.com`;
    const password = 'Blue-Kettle-42';
    const auth = (token: string) => ({ Authorization: `Bearer ${token}` });

    const adminToken = (await (await request.post('/api/auth/login', { data: hrAdmin })).json()).data.accessToken as string;
    const register = async (role: 'Manager' | 'Employee', username: string) => {
      const invitation = await request.post('/api/admin/invitations', {
        headers: auth(adminToken),
        data: { role, managerUsername: role === 'Employee' ? managerUsername : null, expiresInDays: 1 }
      });
      const registered = await request.post('/api/auth/register', {
        data: {
          username, password, role, registerKey: (await invitation.json()).data.code,
          firstName: role, lastName: suffix, department: 'Platform'
        }
      });
      expect(registered.ok()).toBeTruthy();
      return (await registered.json()).data.accessToken as string;
    };
    const managerToken = await register('Manager', managerUsername);
    const employeeToken = await register('Employee', employeeUsername);

    // Who joins during the year gets fewer days
    const { annualDaysLeft } = (await (await request.get('/api/leave-availability', {
      headers: auth(employeeToken), params: { from: '2027-01-01', to: '2027-01-02' }
    })).json()).data;
    const day = new Date();
    day.setDate(day.getDate() + 63 + ((8 - day.getDay()) % 7));
    const monday = isoDate(day);
    const created = await request.post('/api/leave-requests', {
      headers: auth(employeeToken),
      data: { leaveType: 'Annual', startDate: monday, endDate: monday, reason: 'Concert' }
    });
    const approved = await request.patch(`/api/leave-requests/${(await created.json()).data.id}/approve`, { headers: auth(managerToken) });
    expect(approved.ok()).toBeTruthy();

    const signIn = async (username: string, secret: string) => {
      const page = await (await browser.newContext()).newPage();
      await page.goto('/auth/login');
      await page.getByLabel('Username').fill(username);
      await page.getByLabel('Password').fill(secret);
      await page.getByRole('button', { name: 'Sign in' }).click();
      await expect(page).toHaveURL(/\/dashboard$/);
      return page;
    };

    /** In the newest email to the address, waiting until it is there. */
    const findInEmails = async (pattern: RegExp): Promise<RegExpExecArray> => {
      const mailpit = process.env['E2E_MAILPIT_URL'] ?? 'http://localhost:8025';
      let match: RegExpExecArray | null = null;
      await expect(async () => {
        const found = await (await request.get(`${mailpit}/api/v1/search`, { params: { query: `to:${address}` } })).json();
        const email = await (await request.get(`${mailpit}/api/v1/message/${found.messages[0].ID}`)).json();
        match = pattern.exec(email.Text);
        expect(match).not.toBeNull();
      }).toPass({ timeout: 15_000 });
      return match!;
    };

    // 1. The employee asks, and the leave stays approved until the manager agrees
    const employeePage = await signIn(employeeUsername, password);
    await employeePage.goto('/employee/leave');
    await employeePage.getByRole('button', { name: 'Ask to cancel' }).click();
    const dialog = employeePage.getByRole('dialog');
    await dialog.getByLabel('Reason').fill('The concert is off');
    await dialog.getByRole('button', { name: 'Ask to cancel' }).click();
    await expect(employeePage.getByText('You asked to cancel this leave.')).toBeVisible();

    const managerPage = await signIn(managerUsername, password);
    await managerPage.goto('/manager/requests');
    await managerPage.getByLabel('Status').click();
    await managerPage.getByRole('option', { name: 'Asks to cancel' }).click();
    await expect(managerPage.getByText('Asks to cancel: The concert is off')).toBeVisible();
    await managerPage.getByRole('button', { name: 'Cancel leave' }).click();
    await expect(managerPage.getByText('Leave cancelled')).toBeVisible();

    await employeePage.reload();
    await expect(employeePage.locator('app-leave-row').getByText('Cancelled')).toBeVisible();
    await expect(employeePage.getByText(`You have ${annualDaysLeft} annual`)).toBeVisible();

    // 2. Only with the password the address for the links changes
    await employeePage.getByRole('button', { name: 'Account settings' }).click();
    const settings = employeePage.getByRole('dialog');
    await settings.getByLabel('Email address').fill(address);
    await settings.getByLabel('Current password').first().fill(password);
    await settings.getByRole('button', { name: 'Save preferences' }).click();
    await expect(employeePage.getByText('Notification preferences saved')).toBeVisible();
    await settings.getByLabel('Code from the email').fill((await findInEmails(/code is (\d{6})/))[1]);
    await settings.getByRole('button', { name: 'Confirm address' }).click();
    await expect(settings.getByText('Email address confirmed')).toBeVisible();

    // 3. The emailed link sets a new password
    const page = await (await browser.newContext()).newPage();
    await page.goto('/auth/login');
    await page.getByRole('link', { name: 'Forgot password?' }).click();
    // The sign-in page has a field of the same name, and stays until the next page is loaded
    await expect(page.getByRole('heading', { name: 'Forgot password' })).toBeVisible();
    await page.getByLabel('Username').fill(employeeUsername);
    await page.getByRole('button', { name: 'Email me a link' }).click();
    await expect(page.getByText('a link is on its way')).toBeVisible();

    await page.goto((await findInEmails(/\/auth\/reset-password#token=\w+/))[0]);
    await page.getByLabel('New password').fill('Green-Teapot-77');
    await page.getByRole('button', { name: 'Change password' }).click();
    await expect(page).toHaveURL(/\/auth\/login$/);
    await signIn(employeeUsername, 'Green-Teapot-77');
  });

  test('a manager turns on two-step sign-in and needs a code from then on', async ({ page, request }) => {
    const username = `e2e.2fa.${Date.now().toString(36)}`;
    const password = 'Blue-Kettle-42';
    const adminToken = (await (await request.post('/api/auth/login', { data: hrAdmin })).json()).data.accessToken as string;
    const invitation = await request.post('/api/admin/invitations', {
      headers: { Authorization: `Bearer ${adminToken}` },
      data: { role: 'Manager', expiresInDays: 1 }
    });
    const registered = await request.post('/api/auth/register', {
      data: {
        username, password, role: 'Manager', registerKey: (await invitation.json()).data.code,
        firstName: 'Mina', lastName: 'Manager', department: 'Platform'
      }
    });
    expect(registered.ok()).toBeTruthy();

    const enterPassword = async () => {
      await page.goto('/auth/login');
      await page.getByLabel('Username').fill(username);
      await page.getByLabel('Password').fill(password);
      await page.getByRole('button', { name: 'Sign in' }).click();
    };
    await enterPassword();
    await expect(page).toHaveURL(/\/dashboard$/);
    await page.getByRole('button', { name: 'Account settings' }).click();
    const settings = page.locator('app-two-factor-settings');
    await settings.getByLabel('Current password').fill(password);
    await settings.getByRole('button', { name: 'Set up' }).click();
    await expect(settings.getByRole('img', { name: 'QR code' })).toBeVisible();
    const key = (await settings.locator('.key').textContent())!;
    await settings.getByLabel('Code of the app').fill(codeOfApp(key));
    await settings.getByRole('button', { name: 'Turn on' }).click();
    await expect(settings.locator('.codes li')).toHaveCount(8);

    await page.context().clearCookies();
    await enterPassword();
    await expect(page.getByText('Enter the code of your authenticator app.')).toBeVisible();
    // The code before is used up, and the API also takes the next one
    await page.getByLabel('Code of the app').fill(codeOfApp(key, 1));
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page).toHaveURL(/\/dashboard$/);
  });

  test('the app changes to Thai and stays Thai after a reload', async ({ page }) => {
    // The headers of Nginx once kept the styles and icons from loading
    const blocked: string[] = [];
    page.on('console', (message) => {
      if (message.text().includes('Content Security Policy')) {
        blocked.push(message.text());
      }
    });
    await page.goto('/auth/login');
    await page.getByRole('button', { name: 'Switch language' }).click();
    await expect(page.getByRole('heading', { name: 'เข้าสู่ระบบ' })).toBeVisible();
    await expect(page).toHaveTitle('เข้าสู่ระบบ | ระบบจัดการวันลา');

    await page.reload();
    await expect(page.getByLabel('ชื่อผู้ใช้')).toBeVisible();
    expect(blocked).toEqual([]);
  });

  test('enforces team daily leave limit, sick attachment policy, manager delegation, and optimistic concurrency', async ({
    request
  }) => {
    const suffix = Date.now().toString(36);
    const adminLogin = await request.post('/api/auth/login', { data: hrAdmin });
    const adminToken = (await adminLogin.json()).data.accessToken as string;
    const auth = (token: string) => ({ Authorization: `Bearer ${token}` });

    async function createUser(role: 'Manager' | 'Employee', username: string, managerUsername?: string): Promise<string> {
      const invRes = await request.post('/api/admin/invitations', {
        headers: auth(adminToken),
        data: { role, managerUsername: managerUsername ?? null, expiresInDays: 1 }
      });
      const code = (await invRes.json()).data.code as string;
      const regRes = await request.post('/api/auth/register', {
        data: {
          username,
          password: 'Blue-Kettle-42',
          registerKey: code,
          role,
          firstName: role,
          lastName: suffix,
          department: 'Platform',
          managerUsername: managerUsername ?? null
        }
      });
      expect(regRes.ok()).toBeTruthy();
      return (await regRes.json()).data.accessToken as string;
    }

    const mgrName = `e2e.lim.mgr.${suffix}`;
    const delegateName = `e2e.del.mgr.${suffix}`;
    const emp1Name = `e2e.lim.emp1.${suffix}`;
    const emp2Name = `e2e.lim.emp2.${suffix}`;

    const mgrToken = await createUser('Manager', mgrName);
    const delegateToken = await createUser('Manager', delegateName);
    const emp1Token = await createUser('Employee', emp1Name, mgrName);
    const emp2Token = await createUser('Employee', emp2Name, mgrName);

    // Next Monday + 6 weeks (far enough to avoid collisions)
    const day = new Date();
    day.setDate(day.getDate() + 42 + ((8 - day.getDay()) % 7));
    const mondayIso = isoDate(day);

    // 1. Manager sets team daily leave limit to 1
    const limitRes = await request.put('/api/team/leave-limit', {
      headers: auth(mgrToken),
      data: { maxAwayPerDay: 1 }
    });
    expect(limitRes.ok()).toBeTruthy();

    // Employee 1 books Monday; Employee 2 gets 409 TEAM_DAY_FULL
    const req1Res = await request.post('/api/leave-requests', {
      headers: auth(emp1Token),
      data: { leaveType: 'Annual', startDate: mondayIso, endDate: mondayIso, reason: 'First booking' }
    });
    expect(req1Res.ok()).toBeTruthy();
    const req1 = (await req1Res.json()).data;

    const req2Res = await request.post('/api/leave-requests', {
      headers: auth(emp2Token),
      data: { leaveType: 'Annual', startDate: mondayIso, endDate: mondayIso, reason: 'Second booking' }
    });
    expect(req2Res.status()).toBe(409);
    expect((await req2Res.json()).code).toBe('TEAM_DAY_FULL');

    // 2. Optimistic concurrency conflict (stale version)
    const staleRes = await request.put(`/api/leave-requests/${req1.id}`, {
      headers: auth(emp1Token),
      data: { leaveType: 'Annual', startDate: mondayIso, endDate: mondayIso, reason: 'Stale edit', version: req1.version + 999 }
    });
    expect(staleRes.status()).toBe(409);
    expect((await staleRes.json()).code).toBe('CONCURRENT_MODIFICATION');

    // 3. Leave policy sick attachment requirement + manager delegation
    const policyBefore = (await (await request.get('/api/leave-policy', { headers: auth(adminToken) })).json()).data;
    try {
      await request.put('/api/leave-policy', {
        headers: auth(adminToken),
        data: { ...policyBefore, sickAttachmentThresholdDays: 1 }
      });

      const delRes = await request.post('/api/team/delegations', {
        headers: auth(mgrToken),
        data: { delegateUsername: delegateName, startDate: '2026-01-01', endDate: '2028-12-31' }
      });
      expect(delRes.ok()).toBeTruthy();

      const tuesday = new Date(day);
      tuesday.setDate(tuesday.getDate() + 1);
      const tuesdayIso = isoDate(tuesday);

      const sickRes = await request.post('/api/leave-requests', {
        headers: auth(emp2Token),
        data: { leaveType: 'Sick', startDate: tuesdayIso, endDate: tuesdayIso, reason: 'Clinic visit' }
      });
      expect(sickRes.ok()).toBeTruthy();
      const sickId = (await sickRes.json()).data.id as string;

      // Delegate cannot approve without attachment
      const blockedApprove = await request.patch(`/api/leave-requests/${sickId}/approve`, {
        headers: auth(delegateToken)
      });
      expect(blockedApprove.status()).toBe(409);
      expect((await blockedApprove.json()).code).toBe('ATTACHMENT_REQUIRED');

      // Upload medical cert PDF, then delegate approves
      const uploadRes = await request.post(`/api/leave-requests/${sickId}/attachments`, {
        headers: auth(emp2Token),
        multipart: {
          file: { name: 'cert.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.7\ncert') }
        }
      });
      expect(uploadRes.ok()).toBeTruthy();

      const okApprove = await request.patch(`/api/leave-requests/${sickId}/approve`, {
        headers: auth(delegateToken)
      });
      expect(okApprove.ok()).toBeTruthy();
    } finally {
      await request.put('/api/leave-policy', {
        headers: auth(adminToken),
        data: policyBefore
      });
    }
  });

  test('supports Thai UTF-8 BOM CSV export and HR user deactivation', async ({ request }) => {
    const suffix = Date.now().toString(36);
    const adminLogin = await request.post('/api/auth/login', { data: hrAdmin });
    const adminToken = (await adminLogin.json()).data.accessToken as string;
    const auth = (token: string) => ({ Authorization: `Bearer ${token}` });

    // Thai CSV export starts with UTF-8 BOM and Thai headers
    const csvRes = await request.get('/api/admin/reports/leave-requests.csv?lang=th', {
      headers: auth(adminToken)
    });
    expect(csvRes.ok()).toBeTruthy();
    const csvBytes = await csvRes.body();
    expect([csvBytes[0], csvBytes[1], csvBytes[2]]).toEqual([0xef, 0xbb, 0xbf]);
    expect(csvBytes.subarray(3).toString('utf8')).toContain('รหัส,ชื่อพนักงาน,แผนก');

    // Create and deactivate an employee
    const invRes = await request.post('/api/admin/invitations', {
      headers: auth(adminToken),
      data: { role: 'Employee', expiresInDays: 1 }
    });
    const code = (await invRes.json()).data.code as string;
    const username = `e2e.deact.${suffix}`;
    const regRes = await request.post('/api/auth/register', {
      data: { username, password: 'Blue-Kettle-42', registerKey: code, role: 'Employee', firstName: 'Temp', lastName: 'User', department: 'Ops' }
    });
    expect(regRes.ok()).toBeTruthy();

    const usersRes = await request.get(`/api/admin/users?q=${username}`, { headers: auth(adminToken) });
    const targetUser = (await usersRes.json()).data.items[0];
    expect(targetUser.username).toBe(username);

    const deactRes = await request.patch(`/api/admin/users/${targetUser.id}/status`, {
      headers: auth(adminToken),
      data: { isActive: false }
    });
    expect(deactRes.ok()).toBeTruthy();

    const loginRes = await request.post('/api/auth/login', {
      data: { username, password: 'Blue-Kettle-42' }
    });
    expect(loginRes.status()).toBe(403);
    expect((await loginRes.json()).code).toBe('ACCOUNT_DEACTIVATED');
  });

  test('HR adds a leave type, and an employee asks for it', async ({ browser, request }) => {
    const suffix = Date.now().toString(36);
    const username = `e2e.type.${suffix}`;
    const password = 'Blue-Kettle-42';
    // Types are never deleted, and names have only letters
    const type = `Study ${[...suffix].map((c) => String.fromCharCode(97 + parseInt(c, 36) % 26)).join('')}`;

    const adminToken = (await (await request.post('/api/auth/login', { data: hrAdmin })).json()).data.accessToken as string;
    const headers = { Authorization: `Bearer ${adminToken}` };
    const invitation = await request.post('/api/admin/invitations', { headers, data: { role: 'Employee', expiresInDays: 1 } });
    const registered = await request.post('/api/auth/register', {
      data: {
        username, password, role: 'Employee', registerKey: (await invitation.json()).data.code,
        firstName: 'Tina', lastName: 'Type', department: 'Platform'
      }
    });
    expect(registered.ok()).toBeTruthy();

    const signIn = async (user: { username: string; password: string }) => {
      const page = await (await browser.newContext()).newPage();
      await page.goto('/auth/login');
      await page.getByLabel('Username').fill(user.username);
      await page.getByLabel('Password').fill(user.password);
      await page.getByRole('button', { name: 'Sign in' }).click();
      await expect(page).toHaveURL(/\/dashboard$/);
      return page;
    };

    const adminPage = await signIn(hrAdmin);
    await adminPage.goto('/admin/users');
    const card = adminPage.locator('app-leave-types');
    await card.getByLabel('English name').fill(type);
    await card.getByLabel('Thai name').fill('ลาเรียน');
    await card.getByLabel('Days per year').fill('3');
    await card.getByRole('button', { name: 'Add leave type' }).click();
    await expect(card.getByRole('cell', { name: type })).toBeVisible();

    const page = await signIn({ username, password });
    await page.goto('/employee/leave');
    await expect(page.getByText(`${type}: 3 days left.`)).toBeVisible();
    await page.getByLabel('Leave type').click();
    await page.getByRole('option', { name: type }).click();
    await page.getByLabel('Start date').fill(mondayInThreeWeeks());
    await page.getByLabel('Reason').fill('Exam');
    await page.getByRole('button', { name: 'Send request' }).click();
    await expect(page.getByText('Leave request sent')).toBeVisible();
    await expect(page.getByText(`${type}: 2 days left.`)).toBeVisible();

    // Hidden again, so it does not stay in the way
    await card.getByRole('row', { name: type }).getByRole('button', { name: 'Edit' }).click();
    await card.getByLabel('Employees can ask for it').uncheck();
    await card.getByRole('button', { name: 'Save leave type' }).click();
    await expect(card.getByRole('row', { name: type })).toContainText('Hidden');
    await adminPage.context().close();
    await page.context().close();
  });
});
