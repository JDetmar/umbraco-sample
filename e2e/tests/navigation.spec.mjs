// Navigation journeys (TST-12, CMP-01, ES-035): the mega-menu as a disclosure pattern for keyboard and pointer users,
// the small-screen menu, breadcrumbs, and every destination reachable without script (docs/components/site-chrome.md).
import AxeBuilder from '@axe-core/playwright';
import { expect, test } from './fixtures.mjs';

const mainNav = (page) => page.getByRole('navigation', { name: 'Main' });

/** WCAG 2.2 A and AA, plus the best-practice rules, on the page as it is now: an open panel is scanned too. */
async function expectNoAxeViolations(page) {
  const results = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa', 'best-practice'])
    .analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.map((n) => n.target.join(' ')).join(', ')})`)).toEqual([]);
}

/** Tabs forward until the locator has focus; a bounded loop, so a missing target fails instead of hanging. */
async function tabTo(page, locator) {
  for (let i = 0; i < 40 && !(await locator.evaluate((el) => el === document.activeElement)); i++) {
    await page.keyboard.press('Tab');
  }
  await expect(locator).toBeFocused();
}

/**
 * Exactly one top-level list item carries c-nav__item--current, the class a theme styles the mark through
 * (docs/themes.md), and its control is the one marked aria-current. CSS locators: on small screens the items are hidden.
 */
async function expectCurrentItem(page, control, current, name) {
  await expect(page.locator('.c-nav__item--current')).toHaveCount(1);
  const marked = page.locator(`.c-nav__item--current > ${control}`);
  await expect(marked).toHaveText(name);
  await expect(marked).toHaveAttribute('aria-current', current);
}

test('the item that holds the page says so, before and after the module turns it into a button', async ({ page }) => {
  // CSS locators, not roles: on small screens the navigation is behind the closed Menu, so its items are hidden.
  const toggle = (name) => page.locator('button.c-nav__toggle', { hasText: name });

  // A page under a panel: the panel's button keeps aria-current="true" once the module has replaced the link.
  await page.goto('/enterprise-advisory/financial-services/');
  await expect(page.locator('[data-site-header][data-enhanced]')).toHaveCount(1);
  await expect(toggle('Enterprise advisory')).toHaveAttribute('aria-current', 'true');
  await expect(toggle('Workforce solutions')).not.toHaveAttribute('aria-current');
  await expectCurrentItem(page, 'button.c-nav__toggle', 'true', 'Enterprise advisory');

  // A plain top-level link to the page itself is the current page.
  await page.goto('/sustainability/');
  await expect(page.locator('.c-nav__link a', { hasText: 'Sustainability' })).toHaveAttribute('aria-current', 'page');
  await expectCurrentItem(page, '.c-nav__link > a', 'page', 'Sustainability');

  // On the home page nothing is current.
  await page.goto('/');
  await expect(page.locator('.c-nav__item--current')).toHaveCount(0);
});

test.describe('wide screens', () => {
  test.skip(({ isMobile }) => isMobile, 'the panels sit in the visible navigation bar on wide screens');

  test('a keyboard user opens a panel with Enter or Space, and Escape closes it and returns focus', async ({ page }) => {
    await page.goto('/');
    const button = mainNav(page).getByRole('button', { name: 'Enterprise advisory' });
    const panel = page.locator('#nav-panel-1');

    await expect(button).toHaveAttribute('aria-expanded', 'false');
    await expect(button).toHaveAttribute('aria-controls', 'nav-panel-1');
    await expect(panel).toBeHidden();

    await tabTo(page, button);
    await page.keyboard.press('Enter');
    await expect(button).toHaveAttribute('aria-expanded', 'true');
    await expect(panel).toBeVisible();

    // Focus moves into the open panel in reading order.
    await page.keyboard.press('Tab');
    await expect(panel.getByRole('link', { name: 'Enterprise advisory overview' })).toBeFocused();

    await page.keyboard.press('Escape');
    await expect(panel).toBeHidden();
    await expect(button).toHaveAttribute('aria-expanded', 'false');
    await expect(button).toBeFocused();

    await page.keyboard.press('Space');
    await expect(panel).toBeVisible();
    await page.keyboard.press('Space');
    await expect(panel).toBeHidden();
  });

  test('a panel closes when keyboard focus leaves the navigation, so it never hides what has focus', async ({ page }) => {
    await page.goto('/fixture-minimal/');
    const button = mainNav(page).getByRole('button', { name: 'Enterprise advisory' });
    const panel = page.locator('#nav-panel-1');

    await tabTo(page, button);
    await page.keyboard.press('Enter');
    await expect(panel).toBeVisible();

    for (let i = 0; i < 40 && (await mainNav(page).evaluate((nav) => nav.contains(document.activeElement))); i++) {
      await page.keyboard.press('Tab');
    }
    await expect(page.getByRole('navigation', { name: 'Breadcrumb' }).getByRole('link').first()).toBeFocused();
    await expect(panel).toBeHidden();
    await expect(button).toHaveAttribute('aria-expanded', 'false');
  });

  test('an open panel passes the accessibility rules', async ({ page }) => {
    await page.goto('/');
    await mainNav(page).getByRole('button', { name: 'Enterprise advisory' }).click();
    await expect(page.locator('#nav-panel-1')).toBeVisible();

    await expectNoAxeViolations(page);
  });

  test('only one panel is open at a time, and a click outside closes it', async ({ page }) => {
    await page.goto('/');
    const advisory = mainNav(page).getByRole('button', { name: 'Enterprise advisory' });
    const about = mainNav(page).getByRole('button', { name: 'About' });

    await advisory.click();
    await expect(page.locator('#nav-panel-1')).toBeVisible();

    await about.click();
    // The panel's id follows the item's position, so it is read from the button rather than assumed.
    const aboutPanel = page.locator(`#${await about.getAttribute('aria-controls')}`);
    await expect(aboutPanel).toBeVisible();
    await expect(page.locator('#nav-panel-1')).toBeHidden();
    await expect(advisory).toHaveAttribute('aria-expanded', 'false');

    await page.locator('main').click();
    await expect(aboutPanel).toBeHidden();
    await expect(about).toHaveAttribute('aria-expanded', 'false');
  });

  test('a visitor reaches a page through a panel', async ({ page }) => {
    await page.goto('/');

    await mainNav(page).getByRole('button', { name: 'Enterprise advisory' }).click();
    await page.locator('#nav-panel-1').getByRole('link', { name: 'Financial services' }).click();

    await expect(page).toHaveURL(/\/enterprise-advisory\/financial-services\/$/);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Financial services');
  });
});

test.describe('small screens', () => {
  test.skip(({ isMobile }) => !isMobile, 'the menu button shows only on small screens');

  test('the menu button toggles the navigation, and Escape closes the panel, then the menu', async ({ page }) => {
    await page.goto('/');
    const menu = page.getByRole('button', { name: 'Menu' });
    const nav = mainNav(page);

    await expect(nav).toBeHidden();
    await expect(menu).toHaveAttribute('aria-expanded', 'false');
    await expect(menu).toHaveAttribute('aria-controls', 'site-nav');

    await menu.click();
    await expect(menu).toHaveAttribute('aria-expanded', 'true');
    await expect(nav).toBeVisible();

    const advisory = nav.getByRole('button', { name: 'Enterprise advisory' });
    await advisory.click();
    await expect(page.locator('#nav-panel-1')).toBeVisible();

    await page.keyboard.press('Escape');
    await expect(page.locator('#nav-panel-1')).toBeHidden();
    await expect(advisory).toBeFocused();

    await page.keyboard.press('Escape');
    await expect(nav).toBeHidden();
    await expect(menu).toBeFocused();

    await menu.click();
    await expect(nav).toBeVisible();
    await menu.click();
    await expect(nav).toBeHidden();
  });

  test('the open menu and an open panel pass the accessibility rules', async ({ page }) => {
    await page.goto('/');
    await page.getByRole('button', { name: 'Menu' }).click();
    await mainNav(page).getByRole('button', { name: 'Enterprise advisory' }).click();
    await expect(page.locator('#nav-panel-1')).toBeVisible();

    await expectNoAxeViolations(page);
  });
});

test.describe('without script', () => {
  test.use({ javaScriptEnabled: false });

  test('every destination is a plain link, and panels open as link targets', async ({ page, isMobile }) => {
    await page.goto('/');

    // The search form's submit button works without script; every other control starts as a link.
    await expect(page.getByRole('button').and(page.locator(':not(.c-search-form__submit)'))).toHaveCount(0);
    if (isMobile) {
      await page.getByRole('link', { name: 'Menu' }).click();
    }
    const nav = mainNav(page);
    await expect(nav).toBeVisible();

    await nav.getByRole('link', { name: 'Enterprise advisory' }).click();
    const panel = page.locator('#nav-panel-1');
    await expect(panel).toBeVisible();

    // The panel can be put away again without script.
    await panel.getByRole('link', { name: 'Close Enterprise advisory' }).click();
    await expect(panel).toBeHidden();
    await expect(nav).toBeVisible();

    await nav.getByRole('link', { name: 'Enterprise advisory' }).click();
    await panel.getByRole('link', { name: 'Healthcare' }).click();
    await expect(page).toHaveURL(/\/enterprise-advisory\/healthcare\/$/);
  });

  test('the item that holds the page says so, and its list item carries the class a theme styles', async ({ page }) => {
    await page.goto('/enterprise-advisory/financial-services/');
    await expectCurrentItem(page, 'a.c-nav__toggle', 'true', 'Enterprise advisory');

    await page.goto('/sustainability/');
    await expectCurrentItem(page, '.c-nav__link > a', 'page', 'Sustainability');

    await page.goto('/');
    await expect(page.locator('.c-nav__item--current')).toHaveCount(0);
  });
});

test('breadcrumbs lead from the current page back to the home page', async ({ page }) => {
  await page.goto('/fixture-maximal/');

  const breadcrumbs = page.getByRole('navigation', { name: 'Breadcrumb' });
  await expect(breadcrumbs.getByRole('listitem')).toHaveCount(2);
  await expect(breadcrumbs.getByRole('link', { name: 'Component fixture: maximal' })).toHaveAttribute('aria-current', 'page');

  await breadcrumbs.getByRole('link', { name: 'Example Advisory Group' }).click();
  await expect(page).toHaveURL(/\/$/);
  await expect(page.getByRole('navigation', { name: 'Breadcrumb' })).toHaveCount(0);
});
