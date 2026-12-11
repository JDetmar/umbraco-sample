// The multi-site host in a real browser (docs/multi-site.md, ADR 0024): each hostname shows its own site, in its own
// theme, and never the other site's pages. Integration tests check the same on the server; this checks what a visitor
// sees. axe and the visual baselines cover these pages through pages.mjs.
import { expect, test } from './fixtures.mjs';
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

  // What a visitor does: follow the site's own links and stay on the address they came in on, port included. A link
  // built from the site's bound domain, which has no port, would leave for port 80 (docs/multi-site.md).
  test(`${site}'s main navigation and footer links open its pages on the same host and port`, async ({ page, isMobile }) => {
    const origin = new URL(siteUrl(site)).origin;

    await page.goto(siteUrl(site));
    if (isMobile) {
      await page.getByRole('button', { name: 'Menu' }).click();
    }
    await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'News', exact: true }).click();
    await expect(page).toHaveURL(`${origin}/news/`);
    await expect(page.locator('h1')).toHaveText('News');
    // The navigation marks the page it holds; it compares site paths, so an absolute link was never marked.
    await expect(page.locator('nav[aria-label="Main"] a[aria-current="page"]')).toHaveText('News');

    await page.getByRole('navigation', { name: 'Footer' }).getByRole('link', { name: 'About us', exact: true }).click();
    await expect(page).toHaveURL(`${origin}/about-us/`);
    await expect(page.locator('h1')).toHaveText('About us');
  });
}
