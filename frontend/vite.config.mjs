import { createHash } from 'node:crypto';
import { mkdirSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { defineConfig } from 'vite';
import { themes } from './scripts/themes.mjs';

const repository = fileURLToPath(new URL('..', import.meta.url));
const outDir = fileURLToPath(new URL('../src/UmbracoSample.Views/wwwroot/dist', import.meta.url));
// Where the module's source map goes: outside the served folder, so the site never ships it. The end-to-end run reads
// it to report the module's coverage by source line (scripts/js-coverage-report.mjs).
const sourceMapPath = join(repository, 'artifacts/frontend/site.js.map');

/** Moves the module's source map out of dist, with its sources named from the repository root. */
function sourceMapOutsideDist() {
  return {
    name: 'source-map-outside-dist',
    writeBundle(_, bundle) {
      const chunk = bundle['site.js'];
      if (!chunk?.map) throw new Error('No source map for site.js.');
      const map = JSON.parse(chunk.map.toString());
      map.sources = map.sources.map((source) => relative(repository, resolve(outDir, source)).replaceAll('\\', '/'));
      // The script the map describes, so the report refuses coverage of a different build.
      map.x_script_sha256 = createHash('sha256').update(chunk.code).digest('hex');
      mkdirSync(dirname(sourceMapPath), { recursive: true });
      writeFileSync(sourceMapPath, JSON.stringify(map));
      rmSync(join(outDir, 'site.js.map'), { force: true });
    },
  };
}

// One stylesheet per theme (dist/site-<theme>.css, docs/themes.md) and one shared first-party module, at stable paths;
// the layout links its site's theme and appends a content hash for caching (asp-append-version). The module is served
// from 'self', so the content security policy is unchanged.
export default defineConfig({
  publicDir: false,
  plugins: [sourceMapOutsideDist()],
  build: {
    outDir,
    emptyOutDir: true,
    cssMinify: 'lightningcss',
    // The layout loads one module; nothing to preload and no polyfill to inject.
    modulePreload: false,
    // 'hidden' leaves site.js byte for byte as without a map (no sourceMappingURL comment); the map itself is moved out.
    sourcemap: 'hidden',
    rollupOptions: {
      input: {
        ...Object.fromEntries(themes.map((theme) => [`site-${theme}`, fileURLToPath(new URL(`src/themes/${theme}/site.css`, import.meta.url))])),
        site: fileURLToPath(new URL('src/site.js', import.meta.url)),
      },
      output: { assetFileNames: '[name][extname]', entryFileNames: '[name].js' },
    },
  },
});
