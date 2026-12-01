// The multi-site host in a real browser (docs/multi-site.md, ADR 0024): each hostname shows its own site, in its own
// theme, and never the other site's pages. Integration tests check the same on the server; this checks what a visitor
// sees. axe and the visual baselines cover these pages through pages.mjs.
import { expect, test } from '@playwright/test';
import { multiSites, siteUrl } from './pages.mjs';

for (const { site, title, theme, articles } of multiSites) {
  const others = multiSites.filter((other) => other.site !== site);

  test(`${site} shows its own home page in its own theme`, async ({ page }) => {
    await page.goto(siteUrl(site));

    await expect(page.locator('h1')).toHaveText(title);
    await expect(page.locator('link[rel="stylesheet"]')).toHaveAttribute('href', new RegExp(`^/dist/site-${theme}\\.css`));
    for (const other of others) {
      await expect(page.getByText(other.title)).toHaveCount(0);
    }
  });

  test(`${site} lists only its own news, linked on its own hostname`, async ({ page }) => {
    await page.goto(siteUrl(site, '/news/'));

    for (const article of articles) {
      await expect(page.getByRole('link', { name: article })).toBeVisible();
    }
    for (const article of others.flatMap((other) => other.articles)) {
      await expect(page.getByRole('link', { name: article })).toHaveCount(0);
    }
    const hosts = await page.locator('a[href]').evaluateAll((anchors) => anchors.map((a) => new URL(a.href).hostname));
    expect(hosts.filter((host) => host.endsWith('.localhost') && host !== `${site}.localhost`)).toEqual([]);
  });
}
