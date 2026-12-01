// What a theme's own stylesheet may hold (docs/themes.md, "What theme.css may contain"; decided 2026-12-01).
// A theme varies components only through tokens. Its theme.css may style the site chrome and nothing else, and it stays
// small, so per-site layers never grow into copies of each other's stylesheets.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { gzipSync } from 'node:zlib';
import { themes } from '../scripts/themes.mjs';

// The site chrome's blocks, the only classes a theme.css may target, with their elements (__) and modifiers (--).
// The wordmark and its mark are c-header__brand and its ::before and ::after. Component styling stays shared.
const chromeBlocks = ['c-header', 'c-nav', 'c-search-form', 'c-notice', 'c-footer', 'c-breadcrumbs'];

// 1.5 KB gzipped per theme.css. Spruce's was 556 bytes when the cap was set (2026-12-01). Raise it only in a reviewed
// pull request that says why the theme needs more than tokens and chrome rules.
const capBytes = 1536;

const isChromeClass = (name) => chromeBlocks.some((block) => name === block || name.startsWith(`${block}__`) || name.startsWith(`${block}--`));

/** A selector list split at its top-level commas, so `:is(.a, .b) c` stays one selector. */
function splitTopLevel(list) {
  const parts = [];
  let depth = 0;
  let current = '';
  for (const ch of list) {
    if (ch === '(') depth += 1;
    if (ch === ')') depth -= 1;
    if (ch === ',' && depth === 0) {
      parts.push(current);
      current = '';
    } else {
      current += ch;
    }
  }
  return [...parts, current].map((s) => s.trim()).filter(Boolean);
}

/** The selectors of every style rule, at any depth, with comments removed; at-rule preludes are left out. */
export function selectorsOf(css) {
  const source = css.replace(/\/\*[\s\S]*?\*\//g, '');
  const selectors = [];
  const preludes = source.matchAll(/([^{}]*)\{/g);
  for (const [, prelude] of preludes) {
    const text = prelude.trim();
    if (text && !text.startsWith('@') && !/^(from|to|\d+%)(\s*,\s*(from|to|\d+%))*$/.test(text)) {
      selectors.push(...splitTopLevel(text));
    }
  }
  return selectors;
}

/** The selectors that reach outside the chrome: no class at all, or any class that is not a chrome block's. */
export function nonChromeSelectors(css) {
  return selectorsOf(css).filter((selector) => {
    const classes = [...selector.matchAll(/\.(-?[_a-zA-Z][\w-]*)/g)].map((m) => m[1]);
    return classes.length === 0 || !classes.every(isChromeClass);
  });
}

for (const theme of themes) {
  const css = readFileSync(new URL(`../src/themes/${theme}/theme.css`, import.meta.url), 'utf8');

  test(`${theme}: theme.css styles only the site chrome`, () => {
    assert.deepEqual(nonChromeSelectors(css), [], 'vary components through tokens; theme.css may target only the chrome blocks');
  });

  test(`${theme}: theme.css is at most ${capBytes} bytes gzipped`, () => {
    const size = gzipSync(css).length;
    assert.ok(size <= capBytes, `theme.css is ${size} bytes gzipped`);
  });
}

test('the chrome check refuses components, bare elements and utilities, and allows chrome rules', () => {
  assert.deepEqual(nonChromeSelectors('.c-card{color:red}.c-hero .c-header{x:1}a{x:1}.u-band{x:1}:is(.c-footer, .c-card) a{x:1}'), ['.c-card', '.c-hero .c-header', 'a', '.u-band', ':is(.c-footer, .c-card) a']);
  assert.deepEqual(
    nonChromeSelectors('/* .c-card */.c-header__brand::before{x:1}.c-notice a,.c-footer a{x:1}:is(.c-notice, .c-footer) :focus-visible{x:1}@media (min-width:48rem){.c-nav__panel{x:1}}@keyframes k{from{x:1}to{x:2}}'),
    [],
  );
});
