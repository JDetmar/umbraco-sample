// The type every component is set in, as the browser computes it, in every theme (TST-11, docs/themes.md). The visual
// baselines render text in the e2e image's fallback fonts, which have only a regular and a bold face, so they cannot
// show a weight change such as 500 to 400 or 600 to 700, nor anything about a named font the image does not have. This
// records the computed weight, family stack, size, line height, letter spacing, style and case of every element that
// holds text, and of every list marker and generated ::before or ::after text, on the flagship's fixture with every
// page block, its form (also with errors, on desktop), and one page of every other template, and compares the record
// with the committed one. The values come from the stylesheets alone, so they are exact whatever fonts are installed:
// a changed token or rule fails here, naming the elements and the old and new values, until `make e2e-update-snapshots`
// records it and the change is reviewed in the pull request. Rules for hover and focus are not recorded; today none of
// them sets these properties (docs/themes.md).
import { expect, expectTheme, test } from './fixtures.mjs';
import { submit } from './form-post.mjs';
import { formPage, templatePages, themes, themeUrl } from './pages.mjs';

const paths = [...new Set(['/fixture-maximal/', formPage.path, ...templatePages.map(({ path }) => path)])];

/**
 * The page's type, keyed by element: its tag and classes, or, for an element without classes, the classes of the
 * nearest ancestor with some and its tag, such as `.c-rich-text strong`; a pseudo-element adds its name, such as
 * `li.c-step::marker`. Elements hidden until a reader opens them, such as the navigation panels, are included: computed
 * type does not depend on display. Values from several elements under one key are kept once each.
 */
const typeOf = () => {
  const properties = ['font-weight', 'font-family', 'font-size', 'line-height', 'letter-spacing', 'font-style', 'text-transform'];
  const classes = (element) => [...element.classList].sort().map((name) => `.${name}`).join('');
  const keyOf = (element) => {
    const tag = element.tagName.toLowerCase();
    if (element.classList.length > 0) return `${tag}${classes(element)}`;
    for (let ancestor = element.parentElement; ancestor; ancestor = ancestor.parentElement) {
      if (ancestor.classList.length > 0) return `${classes(ancestor)} ${tag}`;
    }
    return tag;
  };
  // A field shows text; a hidden input, a checkbox and a radio button show none.
  const holdsText = (element) =>
    (element.tagName === 'INPUT' && !['hidden', 'checkbox', 'radio'].includes(element.type)) ||
    ['SELECT', 'TEXTAREA'].includes(element.tagName) ||
    [...element.childNodes].some((node) => node.nodeType === Node.TEXT_NODE && node.textContent.trim() !== '');
  // Generated text: a ::before or ::after with content, and the marker of a list item that shows one.
  const generated = (element, style) => [
    ...['::before', '::after'].filter((pseudo) => !['none', 'normal', '""'].includes(getComputedStyle(element, pseudo).content)),
    ...(style.display === 'list-item' && style.listStyleType !== 'none' ? ['::marker'] : []),
  ];

  const type = {};
  const add = (key, style) =>
    (type[key] ??= new Set()).add(properties.map((property) => `${property}: ${style.getPropertyValue(property)}`).join('; '));
  for (const element of document.body.querySelectorAll('*')) {
    if (['SCRIPT', 'STYLE'].includes(element.tagName) || element.closest('svg, noscript, template')) continue;
    const style = getComputedStyle(element);
    if (holdsText(element)) add(keyOf(element), style);
    for (const pseudo of generated(element, style)) add(`${keyOf(element)}${pseudo}`, getComputedStyle(element, pseudo));
  }
  return Object.fromEntries(Object.entries(type).map(([key, values]) => [key, [...values]]));
};

for (const theme of themes) {
  test(`the type of every component in ${theme} looks as approved`, async ({ page }, testInfo) => {
    test.setTimeout(120_000);
    const record = {};
    const take = async () => {
      for (const [key, values] of Object.entries(await page.evaluate(typeOf))) {
        for (const value of values) (record[key] ??= new Set()).add(value);
      }
    };
    for (const path of paths) {
      await page.goto(themeUrl(theme, path));
      await expectTheme(page, theme);
      await take();
    }

    // The error summary and messages appear only after a refused post. Posts count against one rate limit
    // (form-post.mjs), so only the desktop project posts, as in visual-states.spec.mjs.
    if (testInfo.project.name === 'desktop') {
      await page.goto(themeUrl(theme, formPage.path));
      const form = page.getByRole('region', { name: 'Contact us' });
      await form.getByLabel('Name', { exact: true }).fill('Mistaken Visitor');
      await form.getByLabel('Email', { exact: true }).fill('not-an-email');
      await submit(page, () => form.getByRole('button', { name: 'Send' }).click());
      await expect(page.getByRole('alert')).toContainText('Please check the form');
      await take();
    }

    // One line per element key, sorted, so a change reads as a short diff in the pull request.
    const sorted = Object.keys(record).sort().map((key) => [key, [...record[key]].sort()]);
    const text = JSON.stringify(Object.fromEntries(sorted.map(([key, values]) => [key, values.length === 1 ? values[0] : values])), null, 2);
    expect(`${text}\n`).toMatchSnapshot(`type-${theme}.json`);
  });
}
