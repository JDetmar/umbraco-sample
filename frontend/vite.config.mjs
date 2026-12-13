import { createHash } from 'node:crypto';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { defineConfig } from 'vite';
import { themeIcons } from './scripts/theme-icons.mjs';
import { themes } from './scripts/themes.mjs';

const repository = fileURLToPath(new URL('..', import.meta.url));
const outDir = fileURLToPath(new URL('../src/UmbracoSample.Views/wwwroot/dist', import.meta.url));
// Where the module's source map goes: outside the served folder, so the site never ships it. The end-to-end run reads
// it to report the module's coverage by source line (scripts/js-coverage-report.mjs).
const sourceMapPath = join(repository, 'artifacts/frontend/site.js.map');

/**
 * Takes the module's source map out of the bundle before anything is written, so it never reaches dist, and writes it
 * outside the served folder with its sources named from the repository root.
 */
function sourceMapOutsideDist() {
  return {
    name: 'source-map-outside-dist',
    generateBundle(_, bundle) {
      const asset = bundle['site.js.map'];
      const chunk = bundle['site.js'];
      if (asset?.type !== 'asset' || chunk?.type !== 'chunk') throw new Error('No source map for site.js.');
      delete bundle['site.js.map'];
      const map = JSON.parse(asset.source.toString());
      map.sources = map.sources.map((source) => relative(repository, resolve(outDir, source)).replaceAll('\\', '/'));
      // The script the map describes, so the report refuses coverage of a different build.
      map.x_script_sha256 = createHash('sha256').update(chunk.code).digest('hex');
      mkdirSync(dirname(sourceMapPath), { recursive: true });
      writeFileSync(sourceMapPath, JSON.stringify(map));
    },
  };
}

// One stylesheet and one tab icon per theme (dist/site-<theme>.css, dist/icon-<theme>.svg, docs/themes.md) and one
// shared first-party module, at stable paths; the layout links its site's theme and appends a content hash for caching
// (asp-append-version). All are served from 'self', so the content security policy is unchanged.
export default defineConfig({
  publicDir: false,
  // Asset URLs in the stylesheets are relative to the stylesheet, so a theme's font resolves under /dist/.
  base: './',
  plugins: [sourceMapOutsideDist(), themeIcons()],
  build: {
    outDir,
    emptyOutDir: true,
    cssMinify: 'lightningcss',
    // The layout loads one module; nothing to preload and no polyfill to inject.
    modulePreload: false,
    // Never inline an asset as a data: URL: fonts are files from 'self' (docs/themes.md, "Fonts").
    assetsInlineLimit: 0,
    // 'hidden' leaves site.js byte for byte as without a map (no sourceMappingURL comment); the map itself is moved out.
    sourcemap: 'hidden',
    rollupOptions: {
      input: {
        ...Object.fromEntries(themes.map((theme) => [`site-${theme}`, fileURLToPath(new URL(`src/themes/${theme}/site.css`, import.meta.url))])),
        site: fileURLToPath(new URL('src/site.js', import.meta.url)),
      },
      // A theme's font gets a content hash in its name, since the layout appends a version only to the stylesheet.
      output: {
        assetFileNames: (asset) => (asset.names.some((name) => name.endsWith('.woff2')) ? 'fonts/[name]-[hash][extname]' : '[name][extname]'),
        entryFileNames: '[name].js',
      },
    },
  },
});
