// Web fonts (docs/themes.md, "Fonts"): each theme's fonts are self-hosted woff2 with font-display: swap, within 2 files
// and 100 KB, only in the themes listed here, declared only in the theme's fonts.css, and budgeted in Lighthouse for the
// sites that wear them. Every heading stack ends in a generic family, so a missing font never leaves headings unstyled.
import assert from 'node:assert/strict';
import { existsSync, readFileSync, statSync } from 'node:fs';
import { test } from 'node:test';
import { downloadedFamilies, fontFaceProblems, fontFiles, maxBytes, maxFiles, onlyFontFaces, runtimeImports } from '../scripts/font-policy.mjs';
import { themes } from '../scripts/themes.mjs';

const dist = new URL('../../src/UmbracoSample.Views/wwwroot/dist/', import.meta.url);
const bundleOf = (theme) => readFileSync(new URL(`site-${theme}.css`, dist), 'utf8');
const tokensOf = (theme) => JSON.parse(readFileSync(new URL(`../build/${theme}/tokens.json`, import.meta.url), 'utf8'));

// The themes that ship a web font. Every other theme downloads none; adding one here is a reviewed change, and a font
// from a third party also needs its entry in docs/dependencies.md.
const themesWithFonts = { harbour: ['Barlow Condensed'] };
const source = (theme, file) => new URL(`../src/themes/${theme}/${file}`, import.meta.url);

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
    assert.deepEqual(downloadedFamilies(css).sort(), [...(themesWithFonts[theme] ?? [])].sort());
  });

  test(`${theme}: the bundle imports nothing at run time`, () => {
    assert.deepEqual(runtimeImports(css), []);
  });

  // site.css imports exactly the tokens, the fonts.css of a theme listed with fonts, the shared styles and theme.css,
  // so no rule reaches the bundle around theme.css's chrome-only check and size cap (theme-css.test.mjs).
  test(`${theme}: site.css imports only its tokens, fonts, the shared styles and theme.css`, () => {
    const imports = [...readFileSync(source(theme, 'site.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/@import\s+['"]([^'"]+)['"]\s*;/g)].map((m) => m[1]);
    const fonts = theme in themesWithFonts ? ['./fonts.css'] : [];
    assert.deepEqual(imports, [`../../../build/${theme}/tokens.css`, ...fonts, '../../shared.css', './theme.css']);
    assert.equal(existsSync(source(theme, 'fonts.css')), fonts.length > 0, 'a theme has a fonts.css exactly when it is listed with fonts');
  });

  if (theme in themesWithFonts) {
    test(`${theme}: fonts.css holds only @font-face rules`, () => {
      assert.ok(onlyFontFaces(readFileSync(source(theme, 'fonts.css'), 'utf8')), 'put every other rule in theme.css, where the chrome check applies');
    });
  }

  test(`${theme}: the heading and display stacks end in a generic family`, () => {
    for (const name of ['FontFamilyHeading', 'FontFamilyDisplay']) {
      const lastFamily = [tokensOf(theme)[name]].flat().join(',').split(',').at(-1).trim();
      assert.ok(['serif', 'sans-serif'].includes(lastFamily), `${name} ends in a generic family, not ${lastFamily}`);
    }
  });
}

test('every listed theme exists', () => {
  for (const theme of Object.keys(themesWithFonts)) assert.ok(themes.includes(theme), theme);
});

// Lighthouse budgets fonts per site, since a page's URL names its site, not its theme (e2e/lighthouserc.cjs).
test('Lighthouse allows fonts on exactly the sites whose theme ships them', () => {
  const settings = JSON.parse(readFileSync(new URL('../../src/UmbracoSample.MultiSite/appsettings.json', import.meta.url), 'utf8'));
  const expected = Object.entries(settings.Site.Themes.Sites).filter(([, theme]) => theme in themesWithFonts).map(([site]) => site).sort();
  const config = readFileSync(new URL('../../e2e/lighthouserc.cjs', import.meta.url), 'utf8');
  const listed = /const fontSites = \[([^\]]*)\]/.exec(config);
  assert.ok(listed, 'e2e/lighthouserc.cjs declares fontSites');
  assert.deepEqual([...listed[1].matchAll(/'([^']+)'/g)].map((m) => m[1]).sort(), expected);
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
  // A face that lists a local font first still downloads its url(), so it counts.
  assert.deepEqual(downloadedFamilies("@font-face{font-family:'Z';src:local(Z),url(./fonts/z.woff2)format(\"woff2\");font-display:swap}"), ['Z']);
  assert.deepEqual(runtimeImports('@import url(https://fonts.example.org/css);.a{}'), ['@import url(https://fonts.example.org/css);']);
  assert.equal(onlyFontFaces('@font-face{font-family:x}.c-card{color:red}'), false);
  assert.equal(onlyFontFaces('/* x */@font-face{font-family:x}'), true);
  // A local-only face, such as a metric fallback, downloads nothing.
  assert.deepEqual(fontFaceProblems("@font-face{font-family:y;src:local('Arial Bold');size-adjust:89%}"), []);
  assert.deepEqual(fontFiles("@font-face{font-family:y;src:local('Arial Bold')}"), []);
});
