import { request } from '@playwright/test';

/** The departments that the tests use. As soon as HR has a list, people can only choose from it. */
export default async function createDepartments(): Promise<void> {
  const api = await request.newContext({ baseURL: process.env['E2E_BASE_URL'] ?? 'http://localhost:4200' });
  const login = await api.post('/api/auth/login', {
    data: { username: process.env['E2E_ADMIN_USER'] ?? 'hradmin', password: process.env['E2E_ADMIN_PASSWORD'] ?? 'Admin@123' }
  });
  const headers = { Authorization: `Bearer ${(await login.json()).data.accessToken}` };
  for (const name of ['Engineering', 'Ops', 'Platform']) {
    const added = await api.post('/api/departments', { headers, data: { name } });
    // From an earlier run
    if (!added.ok() && added.status() !== 409) {
      throw new Error(`Could not add the department ${name}: ${added.status()} ${await added.text()}`);
    }
  }
  await api.dispose();
}
