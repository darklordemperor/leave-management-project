import { APIRequestContext, request } from '@playwright/test';

async function signIn(): Promise<{ api: APIRequestContext; headers: Record<string, string> }> {
  const api = await request.newContext({ baseURL: process.env['E2E_BASE_URL'] ?? 'http://localhost:4200' });
  const login = await api.post('/api/auth/login', {
    data: { username: process.env['E2E_ADMIN_USER'] ?? 'hradmin', password: process.env['E2E_ADMIN_PASSWORD'] ?? 'Admin@123' }
  });
  return { api, headers: { Authorization: `Bearer ${(await login.json()).data.accessToken}` } };
}

/**
 * What all tests share, because they run at the same time. As soon as HR has a list of departments, people can only choose
 * from it. The leave policy is the same for everybody, so no test may change it for itself.
 */
export default async function setUp(): Promise<() => Promise<void>> {
  const { api, headers } = await signIn();
  for (const name of ['Engineering', 'Ops', 'Platform']) {
    const added = await api.post('/api/departments', { headers, data: { name } });
    // From an earlier run
    if (!added.ok() && added.status() !== 409) {
      throw new Error(`Could not add the department ${name}: ${added.status()} ${await added.text()}`);
    }
  }

  const before = (await (await api.get('/api/leave-policy', { headers })).json()).data;
  const changed = await api.put('/api/leave-policy', {
    headers,
    // No other test than the one about it asks for that many days at once, or for sick leave without HR
    data: { ...before, secondApprovalDays: 10, sickAttachmentThresholdDays: 1 }
  });
  if (!changed.ok()) {
    throw new Error(`Could not change the leave policy: ${changed.status()} ${await changed.text()}`);
  }
  await api.dispose();

  return async () => {
    const after = await signIn();
    await after.api.put('/api/leave-policy', { headers: after.headers, data: before });
    await after.api.dispose();
  };
}
