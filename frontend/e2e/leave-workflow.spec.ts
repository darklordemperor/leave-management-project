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
    await managerPage.getByLabel('First name').fill('Mina');
    await managerPage.getByLabel('Last name').fill('Manager');
    await managerPage.getByLabel('Username', { exact: true }).fill(managerUsername);
    await managerPage.getByLabel('Password').fill('Manager@123');
    await managerPage.getByLabel('Role').click();
    await managerPage.getByRole('option', { name: 'Manager' }).click();
    await managerPage.getByLabel('Department').fill('Engineering');
    await managerPage.getByLabel('Invitation code').fill(mgrInviteCode);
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
    await employeePage.getByLabel('First name').fill('Eli');
    await employeePage.getByLabel('Last name').fill('Employee');
    await employeePage.getByLabel('Username', { exact: true }).fill(employeeUsername);
    await employeePage.getByLabel('Password').fill('Employee@123');
    await employeePage.getByLabel('Department').fill('Engineering');
    await employeePage.getByLabel('Invitation code').fill(empInviteCode);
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
});
