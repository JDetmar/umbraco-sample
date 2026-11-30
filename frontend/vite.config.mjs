import { fileURLToPath } from 'node:url';
import { defineConfig } from 'vite';

// One stylesheet and one first-party module at stable paths; the layout appends a content hash for caching
// (asp-append-version). The module is served from 'self', so the content security policy is unchanged.
export default defineConfig({
  publicDir: false,
  build: {
    outDir: fileURLToPath(new URL('../src/UmbracoSample.Web/wwwroot/dist', import.meta.url)),
    emptyOutDir: true,
    cssMinify: 'lightningcss',
    // The layout loads one module; nothing to preload and no polyfill to inject.
    modulePreload: false,
    rollupOptions: {
      input: {
        styles: fileURLToPath(new URL('src/site.css', import.meta.url)),
        site: fileURLToPath(new URL('src/site.js', import.meta.url)),
      },
      // Two entries cannot share a name, so the stylesheet's entry is "styles" and its one asset is named here.
      output: { assetFileNames: 'site[extname]', entryFileNames: '[name].js' },
    },
  },
});
