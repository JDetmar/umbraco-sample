// Every spec imports test and expect from here, so the site module's coverage is collected in every test (ES-002:
// a diagnostic, never a gate). In Chromium, each test's page records V8 block coverage of /dist/site.js and saves it to
// coverage/ under the e2e folder; scripts/js-coverage-report.mjs maps it to source lines after the run.
import { randomUUID } from 'node:crypto';
import { mkdirSync, writeFileSync } from 'node:fs';
import { test as base, expect } from '@playwright/test';

const directory = new URL('../coverage/', import.meta.url);

export const test = base.extend({
  page: async ({ page, browserName, javaScriptEnabled }, use) => {
    // Without script there is nothing to measure, and Chromium refuses to start coverage on such a page.
    if (browserName !== 'chromium' || javaScriptEnabled === false) {
      await use(page);
      return;
    }

    await page.coverage.startJSCoverage({ resetOnNavigation: false });
    await use(page);
    const module = (await page.coverage.stopJSCoverage())
      .filter((entry) => URL.canParse(entry.url) && new URL(entry.url).pathname === '/dist/site.js')
      .map(({ source, functions }) => ({ source, functions }));
    if (module.length > 0) {
      mkdirSync(directory, { recursive: true });
      writeFileSync(new URL(`${randomUUID()}.json`, directory), JSON.stringify(module));
    }
  },
});

export { expect };

/**
 * Fails unless the page's one stylesheet link is the bundle of `theme` (docs/themes.md): its path ends at `.css`,
 * with or without the version query the layout appends. The page loops in the visual, accessibility and
 * layout-stability specs call it for every page, spruce included, and the themed tests call it for their theme. A page
 * that is not the site, or a theme hostname the running AppHost does not map, which falls back to spruce, therefore
 * fails the test instead of being scanned, or approved as a baseline.
 */
export async function expectTheme(page, theme) {
  await expect(page.locator('link[rel="stylesheet"]')).toHaveAttribute('href', new RegExp(`^/dist/site-${theme}\\.css(\\?|$)`));
}
