import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: './tests',
  workers: 1,
  timeout: 60_000,
  reporter: 'list',
  outputDir: './test-results',
  use: {
    baseURL: process.env.APP_BASE_URL ?? 'http://localhost:5173',
    // BROWSER_CHANNEL=chromium uses Playwright's own browser (CI); the default uses installed Edge.
    channel: process.env.BROWSER_CHANNEL === 'chromium' ? undefined : (process.env.BROWSER_CHANNEL ?? 'msedge'),
    viewport: { width: 1280, height: 860 },
    screenshot: 'only-on-failure',
  },
});
