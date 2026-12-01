import { fileURLToPath } from 'node:url';
import { defineConfig } from 'vite';
import { themes } from './scripts/themes.mjs';

// One stylesheet per theme (dist/site-<theme>.css, docs/themes.md) and one shared first-party module, at stable paths;
// the layout links its site's theme and appends a content hash for caching (asp-append-version). The module is served
// from 'self', so the content security policy is unchanged.
export default defineConfig({
  publicDir: false,
  build: {
    outDir: fileURLToPath(new URL('../src/UmbracoSample.Flagship/wwwroot/dist', import.meta.url)),
    emptyOutDir: true,
    cssMinify: 'lightningcss',
    // The layout loads one module; nothing to preload and no polyfill to inject.
    modulePreload: false,
    rollupOptions: {
      input: {
        ...Object.fromEntries(themes.map((theme) => [`site-${theme}`, fileURLToPath(new URL(`src/themes/${theme}/site.css`, import.meta.url))])),
        site: fileURLToPath(new URL('src/site.js', import.meta.url)),
      },
      output: { assetFileNames: '[name][extname]', entryFileNames: '[name].js' },
    },
  },
});
