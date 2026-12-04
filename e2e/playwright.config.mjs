import { defineConfig, devices } from '@playwright/test';

// Runs inside the pinned Playwright image (scripts/e2e.sh), so browsers and fonts match the committed screenshots.
// The multi-site host's pages are on *.localhost hostnames (tests/pages.mjs). Chromium resolves those to this machine;
// where the site runs on the Docker host instead (macOS, scripts/e2e.sh), map them to it. The Host header is unchanged.
const siteHost = new URL(process.env.E2E_BASE_URL ?? 'http://localhost:43835').hostname;
const launchOptions = siteHost === 'localhost' ? {} : { args: [`--host-resolver-rules=MAP *.localhost ${siteHost}`] };

export default defineConfig({
  testDir: './tests',
  // The article index fills in the background after the first-boot import; every test starts once it is complete.
  globalSetup: './global-setup.mjs',
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  // ES-003, ES-005: no automatic retries; a flaky test is a defect to fix, not to retry away.
  retries: 0,
  // ES-043: bounded waits everywhere.
  timeout: 30_000,
  expect: {
    timeout: 5_000,
    // An absolute budget: a ratio over a full page lets a whole recoloured link row through. The per-pixel colour
    // threshold is 0.015, not Playwright's 0.2, which treats light colours such as sand (#f1ece1) and white as equal.
    // It allows a pixelmatch colour delta of about 7.9, under the closest pair of colours any theme uses (plain's paper
    // against white, about 12), so every pair is told apart (docs/themes.md). Text weights show because scripts/e2e.sh
    // makes the image's fonts with bold faces the generic families (e2e/fonts.conf); a weight within regular or bold,
    // which those fonts cannot show, fails the type record instead (tests/type-styles.spec.mjs).
    toHaveScreenshot: { maxDiffPixels: 50, threshold: 0.015, animations: 'disabled' },
  },
  reporter: [['list'], ['html', { open: 'never', outputFolder: 'playwright-report' }]],
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:43835',
    trace: 'retain-on-failure',
    launchOptions,
  },
  projects: [
    { name: 'desktop', use: { ...devices['Desktop Chrome'], viewport: { width: 1280, height: 800 } } },
    { name: 'mobile', use: { ...devices['Pixel 7'] } },
  ],
});
