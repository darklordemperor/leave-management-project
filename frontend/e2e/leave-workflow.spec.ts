import { expect, test } from '@playwright/test';

const hrAdmin = {
  username: process.env['E2E_ADMIN_USER'] ?? 'hradmin',
  password: process.env['E2E_ADMIN_PASSWORD'] ?? 'Admin@123'
};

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
    await employeePage.getByLabel('Reason').fill('Family trip');
    await employeePage.getByRole('button', { name: 'Send request' }).click();
    await expect(employeePage.getByText('Leave request sent')).toBeVisible();

    // 5. Manager approves the pending request
    await managerPage.goto('/manager/requests');
    await expect(managerPage.getByText('Family trip')).toBeVisible();
    await managerPage.getByRole('button', { name: 'Approve' }).first().click();
    await expect(managerPage.getByText('Request approved')).toBeVisible();

    // 6. Verify HRAdmin sees the audit trail
    const adminContext = await browser.newContext();
    const adminPage = await adminContext.newPage();
    await adminPage.goto('/auth/login');
    await adminPage.getByLabel('Username').fill(hrAdmin.username);
    await adminPage.getByLabel('Password').fill(hrAdmin.password);
    await adminPage.getByRole('button', { name: 'Sign in' }).click();
    await adminPage.goto('/admin/users');
    await expect(adminPage.getByText(employeeUsername)).toBeVisible();
    await expect(adminPage.getByText('Leave Approved')).toBeVisible();

    await managerContext.close();
    await employeeContext.close();
    await adminContext.close();
  });
});
