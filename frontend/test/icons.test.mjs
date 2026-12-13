// Tab icons (docs/themes.md, "The tab icon"): every theme provides src/themes/<name>/icon.svg, which names its colours
// only as tokens and holds nothing that could load, run or style anything; the build writes it to dist/icon-<name>.svg
// with the theme's values, and no two themes share an icon.
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { buildIcon, iconProblems, iconSource, themeTokens } from '../scripts/theme-icons.mjs';
import { themes } from '../scripts/themes.mjs';

const dist = new URL('../../src/UmbracoSample.Views/wwwroot/dist/', import.meta.url);
const builtIcon = (theme) => readFileSync(new URL(`icon-${theme}.svg`, dist), 'utf8');

for (const theme of themes) {
  test(`${theme}: provides a tab icon`, () => {
    assert.ok(existsSync(new URL(`../src/themes/${theme}/icon.svg`, import.meta.url)), `src/themes/${theme}/icon.svg is missing`);
  });

  test(`${theme}: the icon names its colours as tokens and holds nothing else that is refused`, () => {
    assert.deepEqual(iconProblems(iconSource(theme)), []);
  });

  test(`${theme}: the build serves the icon with the theme's colours`, () => {
    const built = builtIcon(theme);
    assert.equal(built, buildIcon(iconSource(theme), themeTokens(theme)));
    assert.doesNotMatch(built, /var\(/);
    assert.doesNotMatch(built, /<!--/);
  });
}

test('every theme has its own icon', () => {
  const icons = themes.map(builtIcon);
  assert.equal(new Set(icons).size, themes.length);
});

const icon = (body, root = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32">') => `${root}${body}</svg>`;

test('an icon that follows the rules has no problems', () => {
  const svg = icon(`
    <!-- A comment may say anything: fill="#fff" <script> -->
    <g transform="rotate(45 16 16)">
      <rect width="32" height="32" rx="7" fill="var(--color-brand)" stroke="none"/>
      <path d='M8.5 20 16 12.5 23.5 20' fill="none" stroke="var(--color-accent)" stroke-width="4.5" stroke-linecap="round"/>
    </g>`);
  assert.deepEqual(iconProblems(svg), []);
});

for (const [what, svg] of [
  ['a hex colour', icon('<rect fill="#ffffff"/>')],
  ['a named colour', icon('<rect stroke="white"/>')],
  ['an rgb() colour', icon('<rect stroke="rgb(0, 0, 0)"/>')],
  ['a token that is not a colour', icon('<rect fill="var(--space-m)"/>')],
  ['a style attribute', icon('<rect style="fill: red"/>')],
  ['a style element', icon('<style>rect { fill: red }</style>')],
  ['a script', icon('<script>alert(1)</script>')],
  ['an event handler', icon('<rect onload="alert(1)"/>')],
  ['a link to another resource', icon('<image href="https://tracker.example/p.png"/>')],
  ['a use of another file', icon('<use xlink:href="other.svg#a"/>')],
  ['a single-quoted hex colour', icon("<rect fill='#ff0000'/>")],
  ['spaces around a colour attribute', icon('<rect fill = "#f00"/>')],
  ['an upper-case colour attribute', icon('<rect FILL="#f00"/>')],
  ['currentColor, which is black in an image', icon('<rect fill="currentColor"/>')],
  ['a gradient reference', icon('<rect fill="url(#a)"/>')],
  ['a single-quoted event handler', icon("<rect onload='alert(1)'/>")],
  ['an unquoted attribute', icon('<rect fill=red/>')],
  ['an attribute with no value', icon('<rect hidden/>')],
  ['a filter image', icon("<feImage href='https://tracker.example/p.png'/>")],
  ['an animation that sets a colour', icon('<rect fill="var(--color-brand)"><animate attributeName="fill" to="red"/></rect>')],
  ['an animation that sets a link', icon('<a><set attributeName="href" to="javascript:alert(1)"/></a>')],
  ['a gradient', icon('<linearGradient id="a"><stop stop-color="var(--color-brand)"/></linearGradient>')],
  ['text', icon('<rect fill="var(--color-brand)"/>Hello')],
  ['a CDATA section', icon('<![CDATA[ <script>alert(1)</script> ]]>')],
  ['a document type with entities', `<!DOCTYPE svg [<!ENTITY a "b">]>${icon('<rect fill="var(--color-brand)"/>')}`],
  ['a geometry value that refers to something', icon('<rect width="var(--color-brand)" fill="none"/>')],
  ['another namespace on the root', icon('', '<svg xmlns="http://www.w3.org/1999/xhtml" viewBox="0 0 32 32">')],
  ['a root that is not svg', '<g xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32"><rect fill="none"/></g>'],
  ['attributes on a closing tag', icon('<rect fill="none"></rect onload="alert(1)">')],
  ['a stray closing tag', icon('<rect fill="none"/></g>')],
  ['crossed tags', icon('<g><rect fill="none"></g></rect>')],
  ['a second root', `${icon('<rect fill="none"/>')}<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32"></svg>`],
  ['no closing root tag', '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32"><rect fill="none"/>'],
  ['no viewBox', icon('<rect fill="var(--color-brand)"/>', '<svg xmlns="http://www.w3.org/2000/svg">')],
  ['no SVG namespace', icon('<rect fill="var(--color-brand)"/>', '<svg viewBox="0 0 32 32">')],
]) {
  test(`an icon with ${what} is refused`, () => {
    assert.notDeepEqual(iconProblems(svg), []);
    assert.throws(() => buildIcon(svg, themeTokens(themes[0])));
  });
}

test('a colour token the theme does not define stops the build', () => {
  assert.throws(() => buildIcon(icon('<rect fill="var(--color-not-a-token)"/>'), themeTokens(themes[0])), /--color-not-a-token/);
});

test('the build replaces each token with its value and drops comments and indentation', () => {
  const svg = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32">\n  <!-- A note. -->\n  <rect fill="var(--color-cta-on-button)"/>\n</svg>\n';
  assert.equal(buildIcon(svg, { ColorCtaOnButton: '#123456' }), '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32"><rect fill="#123456"/></svg>\n');
});
