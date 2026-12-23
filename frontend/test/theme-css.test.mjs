// What a theme's own stylesheet may hold (docs/themes.md, "What theme.css may contain"; decided 2026-12-01).
// A theme varies components only through tokens. Its theme.css may style the site chrome and nothing else, and it stays
// small, so per-site layers never grow into copies of each other's stylesheets.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { gzipSync } from 'node:zlib';
import { themes } from '../scripts/themes.mjs';

// The site chrome's blocks, the only classes a theme.css may use, with their elements (__) and modifiers (--).
// The wordmark and its mark are c-header__brand and its ::before and ::after. Component styling stays shared.
const chromeBlocks = ['c-header', 'c-nav', 'c-search-form', 'c-notice', 'c-footer', 'c-breadcrumbs'];

// 1.5 KB gzipped per theme.css, measured without comments, so a comment never uses up the budget. Spruce's was 556
// bytes, comments included, when the cap was set (2026-12-01). Raise it only in a reviewed pull request that says why
// the theme needs more than tokens and chrome rules.
const capBytes = 1536;

// Block at-rules a theme.css may use. Anything else, and every statement at-rule but @charset (so no @import), is refused.
const allowedBlockAtRules = new Set(['media', 'supports', 'container', 'keyframes']);

const isChromeClass = (name) => chromeBlocks.some((block) => name === block || name.startsWith(`${block}__`) || name.startsWith(`${block}--`));

/** Splits at a separator character outside parentheses, so `:is(.a, .b) c` stays together. */
function splitOutsideParens(text, isSeparator) {
  const parts = [];
  let depth = 0;
  let current = '';
  for (const ch of text) {
    if (ch === '(') depth += 1;
    if (ch === ')') depth -= 1;
    if (depth === 0 && isSeparator(ch)) {
      parts.push(current);
      current = '';
    } else {
      current += ch;
    }
  }
  return [...parts, current].map((s) => s.trim()).filter(Boolean);
}

const classNames = (text) => [...text.matchAll(/\.(-?[_a-zA-Z][\w-]*)/g)].map((m) => m[1]);

/** The compounds of a selector: its parts between descendant (space) and child (>) combinators. */
const compoundsOf = (selector) => splitOutsideParens(selector.replace(/>/g, ' '), (ch) => /\s/.test(ch));

/** A compound without its functional pseudo-classes' arguments, and those functions, as [name, argument text]. */
function withoutArguments(compound) {
  let outer = '';
  let depth = 0;
  const functions = [];
  for (const ch of compound) {
    if (ch === '(' && depth++ === 0) functions.push([outer.slice(outer.lastIndexOf(':') + 1).toLowerCase(), '']);
    else if (ch === ')' && --depth === 0) continue;
    else if (depth === 0) outer += ch;
    else functions.at(-1)[1] += ch;
  }
  return { outer, functions };
}

/**
 * Whether everything a compound matches is part of a chrome block: it names a chrome class itself, or through :is() or
 * :where() whose every argument starts in one. A class inside :not() says what the element is not, so it anchors nothing.
 * In a nested rule, & is the enclosing rule, which is checked itself; outside one it is the whole page.
 */
function anchored(compound, nested) {
  if (compound.startsWith('&')) return nested;
  const { outer, functions } = withoutArguments(compound);
  if (classNames(outer).length > 0) return true;
  return functions.some(([name, text]) => {
    const choices = name === 'is' || name === 'where' ? splitOutsideParens(text, (ch) => ch === ',') : [];
    return choices.length > 0 && choices.every((choice) => anchored(compoundsOf(choice)[0], nested));
  });
}

/** Why one selector reaches outside the chrome, or null when it stays inside it; nested when it sits in another rule. */
export function selectorProblem(selector, nested = false) {
  if (/[~+]/.test(selector)) return 'sibling combinator';
  if (/:has\(/i.test(selector)) return ':has()';
  if (selector.includes('#')) return 'id selector';
  if (selector.includes('[')) return 'attribute selector';

  for (const [index, compound] of compoundsOf(selector).entries()) {
    const classes = classNames(compound);
    if (!classes.every(isChromeClass)) return 'class outside the chrome';
    if (index === 0) {
      // The first compound anchors the rule in a chrome block.
      if (!anchored(compound, nested)) return 'not anchored in a chrome block';
    } else if (classes.length === 0 && !/^([a-z][a-z0-9-]*|\*)?(::?[a-z-]+(\([^)]*\))?)*$/i.test(compound)) {
      return 'descendant that is neither a chrome class nor a bare element';
    }
  }
  return null;
}

/** The stylesheet with its comments removed, as the chrome check and the size check both read it. */
export const withoutComments = (css) => css.replace(/\/\*[\s\S]*?\*\//g, '');

/** The size the cap is checked against: the file gzipped without its comments, which the built stylesheet drops too. */
export const gzippedSize = (css) => gzipSync(withoutComments(css)).length;

/** Every problem in a theme stylesheet: refused at-rules, and selectors at any nesting depth that leave the chrome. */
export function themeCssProblems(css) {
  const source = withoutComments(css);
  const problems = [];
  const stack = [];
  let buffer = '';
  for (const ch of source) {
    if (ch === '{') {
      const prelude = buffer.trim();
      buffer = '';
      const parent = stack.at(-1) ?? '';
      if (prelude.startsWith('@')) {
        const name = prelude.slice(1).split(/[\s(]/)[0].toLowerCase();
        if (!allowedBlockAtRules.has(name)) problems.push(`${prelude}: at-rule not allowed`);
      } else if (!parent.startsWith('@keyframes')) {
        for (const selector of splitOutsideParens(prelude, (c) => c === ',')) {
          const problem = selectorProblem(selector, stack.some((outer) => !outer.startsWith('@')));
          if (problem) problems.push(`${selector}: ${problem}`);
        }
      }
      stack.push(prelude);
    } else if (ch === ';') {
      const statement = buffer.trim();
      buffer = '';
      if (statement.startsWith('@') && !/^@charset\b/i.test(statement)) problems.push(`${statement}: at-rule not allowed`);
    } else if (ch === '}') {
      const statement = buffer.trim();
      buffer = '';
      if (statement.startsWith('@') && !/^@charset\b/i.test(statement)) problems.push(`${statement}: at-rule not allowed`);
      stack.pop();
    } else {
      buffer += ch;
    }
  }
  const trailing = buffer.trim();
  if (trailing.startsWith('@') && !/^@charset\b/i.test(trailing)) problems.push(`${trailing}: at-rule not allowed`);
  return problems;
}

for (const theme of themes) {
  const css = readFileSync(new URL(`../src/themes/${theme}/theme.css`, import.meta.url), 'utf8');

  test(`${theme}: theme.css styles only the site chrome`, () => {
    assert.deepEqual(themeCssProblems(css), [], 'vary components through tokens; theme.css may style only the chrome blocks');
  });

  test(`${theme}: theme.css is at most ${capBytes} bytes gzipped`, () => {
    const size = gzippedSize(css);
    assert.ok(size <= capBytes, `theme.css is ${size} bytes gzipped, measured without comments`);
  });
}

test('the size limit counts rules, not comments', () => {
  // Varied text, so gzip cannot fold it into a few bytes.
  const comment =
    '/* Why this rule exists: the mark sits 0.4em before the wordmark, the band keeps 4.5:1 contrast on 3 themes, ' +
    'focus rings stay 2px wide at 200% zoom, the footer links wrap at 18rem, the notice keeps its role, and the ' +
    'header stripe uses the accent token #7 so a theme can retune it without touching this file (see ADR 0024). */';
  for (const theme of themes) {
    const css = readFileSync(new URL(`../src/themes/${theme}/theme.css`, import.meta.url), 'utf8');
    const size = gzippedSize(css);
    const afterFirstRule = css.indexOf('}') + 1;
    const commented = comment + css.slice(0, afterFirstRule) + comment + css.slice(afterFirstRule);
    assert.equal(gzippedSize(commented), size, `${theme}: a comment changed the measured size`);
    const withRule = `${css}.c-footer__extra-probe{outline:3px dotted currentColor}`;
    assert.ok(gzippedSize(withRule) > size, `${theme}: a rule did not change the measured size`);
  }
});

test('the chrome check refuses everything that reaches outside the chrome', () => {
  for (const probe of [
    '.c-card{color:red}',
    '.c-hero .c-header{x:1}',
    'a{x:1}',
    '.u-band{x:1}',
    ':is(.c-footer, .c-card) a{x:1}',
    // Round-3 review probes: siblings, ids, attributes, :has(), nesting after a declaration, and @import.
    '.c-header ~ main p{x:1}',
    '.c-header ~ #main h2{x:1}',
    '.c-footer + * [class*=c-card]{x:1}',
    '.c-header{color:red; .c-nav ~ main p{x:1}}',
    '@import "../../components/card-grid.css";',
    '@import url(x.css)',
    '.c-header:has(.c-card){x:1}',
    '.c-header #main{x:1}',
    '.c-footer [data-x]{x:1}',
    '.c-header main .c-card{x:1}',
    '.c-header{.c-card{x:1}}',
    '@font-face{font-family:x}',
    '@layer x{.c-header{x:1}}',
    // A chrome class that does not hold the rule inside the chrome: one choice of several, or only what :not() excludes.
    ':is(.c-header, main) p{x:1}',
    ':where(main, .c-header) p{x:1}',
    ':not(.c-header){x:1}',
    'main:not(.c-nav) p{x:1}',
    ':is(:not(.c-header)) p{x:1}',
    ':is(main .c-header) p{x:1}',
    ':is(.c-header, :is(.c-nav, body)) p{x:1}',
    ':nth-child(1 of .c-header) p{x:1}',
    ':is(){x:1}',
    // Outside another rule, & is the page's root.
    '& p{x:1}',
    ':is(&, .c-nav) p{x:1}',
    '@media print{& p{x:1}}',
  ]) {
    assert.notDeepEqual(themeCssProblems(probe), [], `allowed ${probe}`);
  }
});

test('the chrome check allows chrome rules, their bare elements, nesting and keyframes', () => {
  assert.deepEqual(
    themeCssProblems(
      '@charset "utf-8";/* .c-card */.c-header__brand::before{x:1}.c-notice a,.c-footer a{x:1}' +
        ':is(.c-notice, .c-footer) :focus-visible{x:1}:where(.c-nav, a:is(.c-header__brand)) a{x:1}' +
        '.c-header:not(.c-header--plain) a:not(:hover){x:1}:is(.c-header > a, .c-nav){x:1}.c-nav > .c-nav__list li{x:1}.c-header{color:red;& .c-nav__toggle{x:1}}' +
        '@media (min-width:48rem){.c-nav__panel{x:1}}@keyframes k{from{x:1}to{x:2}}',
    ),
    [],
  );
});
