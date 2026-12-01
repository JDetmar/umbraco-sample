// Web fonts (docs/themes.md, "Fonts"): each theme's fonts are self-hosted woff2 with font-display: swap, within 2 files
// and 100 KB, and every heading stack ends in a generic family, so a missing font never leaves headings unstyled.
import assert from 'node:assert/strict';
import { readFileSync, statSync } from 'node:fs';
import { test } from 'node:test';
import { fontFaceProblems, fontFiles, maxBytes, maxFiles } from '../scripts/font-policy.mjs';
import { themes } from '../scripts/themes.mjs';

const dist = new URL('../../src/UmbracoSample.Views/wwwroot/dist/', import.meta.url);
const bundleOf = (theme) => readFileSync(new URL(`site-${theme}.css`, dist), 'utf8');
const tokensOf = (theme) => JSON.parse(readFileSync(new URL(`../build/${theme}/tokens.json`, import.meta.url), 'utf8'));

// The themes that ship a web font. Every other theme downloads none; adding one here is a reviewed change, and a font
// from a third party also needs its entry in docs/dependencies.md.
const themesWithFonts = { harbour: ['Barlow Condensed'] };

for (const theme of themes) {
  const css = bundleOf(theme);
  const files = fontFiles(css);

  test(`${theme}: fonts are self-hosted woff2 with font-display: swap`, () => {
    assert.deepEqual(fontFaceProblems(css), []);
  });

  test(`${theme}: fonts are within ${maxFiles} files and ${maxBytes} bytes`, () => {
    assert.ok(files.length <= maxFiles, `${files.length} font files: ${files.join(', ')}`);
    // The built stylesheet names its fonts relative to itself, in dist/.
    const bytes = files.reduce((sum, file) => sum + statSync(new URL(file, dist)).size, 0);
    assert.ok(bytes <= maxBytes, `${bytes} bytes of fonts`);
  });

  test(`${theme}: downloads only the fonts it is listed with`, () => {
    const families = [...css.matchAll(/@font-face\s*\{[^}]*?src:\s*url[^}]*\}/gi)]
      .map((m) => /font-family:\s*['"]?([^;'"]+)/i.exec(m[0])?.[1].trim());
    assert.deepEqual(families.sort(), [...(themesWithFonts[theme] ?? [])].sort());
  });

  test(`${theme}: the heading stack ends in a generic family`, () => {
    const lastFamily = [tokensOf(theme).FontFamilyHeading].flat().join(',').split(',').at(-1).trim();
    assert.ok(['serif', 'sans-serif'].includes(lastFamily), `the heading stack ends in a generic family, not ${lastFamily}`);
  });
}

test('every listed theme exists', () => {
  for (const theme of Object.keys(themesWithFonts)) assert.ok(themes.includes(theme), theme);
});

test('the font policy refuses fonts from elsewhere, other formats and no swap', () => {
  const face = (src, display = 'swap') => `@font-face{font-family:x;src:${src};font-display:${display}}`;
  for (const css of [
    face("url(https://fonts.example.org/x.woff2) format('woff2')"),
    face("url(//cdn.example.org/x.woff2) format('woff2')"),
    face("url(data:font/woff2;base64,AAAA) format('woff2')"),
    face("url(./x.woff) format('woff')"),
    face("url(./x.ttf) format('truetype')"),
    face("url(./x.woff2) format('woff2')", 'block'),
    face("url(./x.woff2) format('woff2')", 'auto'),
  ]) {
    assert.notDeepEqual(fontFaceProblems(css), [], `allowed ${css}`);
  }
  assert.deepEqual(fontFaceProblems(face("url(./fonts/x-1a2b.woff2) format('woff2')")), []);
  // A local-only face, such as a metric fallback, downloads nothing.
  assert.deepEqual(fontFaceProblems("@font-face{font-family:y;src:local('Arial Bold');size-adjust:89%}"), []);
  assert.deepEqual(fontFiles("@font-face{font-family:y;src:local('Arial Bold')}"), []);
});
