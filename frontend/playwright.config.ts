import { defineConfig, devices } from '@playwright/test';

/**
 * End-to-end tests against the running stack (default: http://localhost:4200 via Docker Compose).
 * Run with: npx playwright test (or npm run e2e), and only one browser with --project phone. New contexts of a browser
 * have the size and the touch screen of their project, too.
 */
export default defineConfig({
  testDir: './e2e',
  globalSetup: './e2e/global.setup.ts',
  timeout: 60_000,
  retries: process.env['CI'] ? 1 : 0,
  use: {
    baseURL: process.env['E2E_BASE_URL'] ?? 'http://localhost:4200',
    trace: 'on-first-retry',
    screenshot: 'only-on-failure'
  },
  projects: [
    {
      name: 'chromium',
      use: { ...devices['Desktop Chrome'] }
    },
    {
      name: 'phone',
      use: { ...devices['Pixel 7'] }
    },
    {
      name: 'firefox',
      use: { ...devices['Desktop Firefox'] }
    },
    {
      name: 'webkit',
      use: { ...devices['Desktop Safari'] }
    }
  ]
});
