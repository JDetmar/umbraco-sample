// Lighthouse CI (TST-14, ES-047): performance budgets and category scores for the seeded pages.
// Runs inside the pinned Playwright image through `scripts/e2e.sh --lighthouse` (`make lighthouse`), using that image's Chromium.
// Results stay on disk (.lighthouseci/); nothing is uploaded to a public server.
const { chromium } = require('@playwright/test');

// The stack under test, as scripts/e2e.sh chose it (target.cjs).
const { baseUrl: base, multiSitePort } = require('./target.cjs');
// The multi-site host's pages are absolute: each site on its own *.localhost hostname (docs/multi-site.md, ADR 0024).
const multiSitePages = ['site-a', 'site-b'].flatMap((site) => [`http://${site}.localhost:${multiSitePort}/`, `http://${site}.localhost:${multiSitePort}/news/`]);
// The page header's title-on-image fixtures: the banner image is usually the largest paint, so the LCP warning is its check.
const pageHeaderPaths = ['/fixture-page-header-on-image/', '/fixture-page-header-title-only/', '/fixture-page-header-hidden-title/'];
// The same header with a background video, which has a byte budget of its own below.
const videoPath = '/fixture-page-header-video/';
const allPaths = ['/', '/fixture-empty/', '/fixture-minimal/', '/fixture-maximal/', ...pageHeaderPaths, videoPath, '/fixture-articles/', '/fixture-offices/', '/fixture-expertise/manufacturing/', '/search/?q=synthetic', '/news-and-insights/'];

// CI splits the pages across runners (LIGHTHOUSE_SHARD=1/2, 2/2) so the budgets run in parallel; every page is still
// checked by exactly one shard with the same assertions, provided the CI matrix (.github/workflows/ci.yml, e2e-suite)
// lists every shard from 1/N to N/N. Unset, as in `make lighthouse` locally, every page runs.
function shard(list, spec) {
  if (!spec) return list;
  const match = /^([1-9][0-9]*)\/([1-9][0-9]*)$/.exec(spec);
  if (!match || Number(match[1]) > Number(match[2])) throw new Error(`LIGHTHOUSE_SHARD must look like 1/2, not '${spec}'.`);
  const [index, count] = [Number(match[1]), Number(match[2])];
  return list.filter((_, i) => i % count === index - 1);
}
const paths = shard([...allPaths, ...multiSitePages], process.env.LIGHTHOUSE_SHARD);

// The assertions every page is gated on.
const shared = {
  // Gate on what the site controls and what is stable under CPU emulation.
  'categories:accessibility': ['error', { minScore: 0.95 }],
  'categories:best-practices': ['error', { minScore: 0.9 }],
  'categories:seo': ['error', { minScore: 0.9 }],
  // Link text that says where it goes (WCAG 2.4.4); the SEO score alone would let one "Read more" through.
  'link-text': 'error',
  // Performance scores swing with machine load (CI runners, Apple Silicon emulating amd64), so they warn;
  // the byte and request budgets below are deterministic and fail the build, judged on the worst of the runs.
  'categories:performance': ['warn', { minScore: 0.85 }],
  // One first-party module (dist/site.js) that enhances the navigation; nothing else (docs/components/site-chrome.md).
  'resource-summary:script:count': ['error', { maxNumericValue: 1, aggregationMethod: 'pessimistic' }],
  'resource-summary:script:size': ['error', { maxNumericValue: 5000, aggregationMethod: 'pessimistic' }],
  'resource-summary:third-party:count': ['error', { maxNumericValue: 0, aggregationMethod: 'pessimistic' }],
  // Byte budgets are transfer sizes: the site sends CSS and JS compressed, never pages (StaticAssetCompression).
  'resource-summary:stylesheet:size': ['error', { maxNumericValue: 30000, aggregationMethod: 'pessimistic' }],
  'resource-summary:image:size': ['error', { maxNumericValue: 300000, aggregationMethod: 'pessimistic' }],
  'resource-summary:font:count': ['error', { maxNumericValue: 0, aggregationMethod: 'pessimistic' }],
  'total-byte-weight': ['error', { maxNumericValue: 400000, aggregationMethod: 'pessimistic' }],
  'cumulative-layout-shift': ['error', { maxNumericValue: 0.1, aggregationMethod: 'pessimistic' }],
  'largest-contentful-paint': ['warn', { maxNumericValue: 2500 }],
};

// The font budget is per theme (docs/themes.md, "Fonts"): pages of a site whose theme ships fonts may load at most 2
// files and 100,000 bytes, every other page none. fontSites lists those sites; frontend/test/fonts.test.mjs fails unless
// it names exactly the sites whose theme in src/UmbracoSample.MultiSite/appsettings.json has a fonts.css.
const fontSites = ['site-b'];
const fontSite = `http://(?:${fontSites.join('|')})\\.localhost[:/]`;
const withFonts = (assertions) => ({
  ...assertions,
  'resource-summary:font:count': ['error', { maxNumericValue: 2, aggregationMethod: 'pessimistic' }],
  'resource-summary:font:size': ['error', { maxNumericValue: 100000, aggregationMethod: 'pessimistic' }],
});
// A page with a background video may load one file of at most the upload limit, 4 MB (VideoLimits.MaxBytes, ADR 0039), on
// top of the budget every page has. The other budgets are unchanged, so the video cannot hide growth in anything else.
const videoBytes = 4 * 1024 * 1024;
const withVideo = {
  ...shared,
  'resource-summary:media:size': ['error', { maxNumericValue: videoBytes, aggregationMethod: 'pessimistic' }],
  'total-byte-weight': ['error', { maxNumericValue: 400000 + videoBytes, aggregationMethod: 'pessimistic' }],
};
// Search results pages are noindex by design (docs/components/search.md): Lighthouse's crawlability audit, and so its
// SEO score, would always fail on them. Their other SEO audits still gate.
const search = {
  ...shared,
  'categories:seo': 'off',
  'document-title': 'error',
  'http-status-code': 'error',
  'crawlable-anchors': 'error',
  canonical: 'error',
};

module.exports = {
  ci: {
    collect: {
      url: paths.map((p) => (p.startsWith('http') ? p : base + p)),
      numberOfRuns: 3,
      chromePath: chromium.executablePath(),
      settings: {
        // The container has no user namespace sandbox; the page under test is this site's own synthetic content.
        // Where the sites run on the Docker host (macOS, scripts/e2e.sh), *.localhost is mapped to it, as in Playwright.
        chromeFlags: `--headless=new --no-sandbox --disable-dev-shm-usage${new URL(base).hostname === 'localhost' ? '' : ` --host-resolver-rules="MAP *.localhost ${new URL(base).hostname}"`}`,
        preset: 'desktop',
        // The site is served over plain HTTP/1.1 locally and in CI; HTTPS and HTTP/2 are the edge's job (DEV-010).
        skipAudits: ['is-on-https', 'redirects-http', 'modern-http-insight'],
      },
    },
    assert: {
      // Every page matches exactly one entry: the video fixture, or else search or not, and on a site with fonts or not.
      assertMatrix: [
        { matchingUrlPattern: `^(?!${fontSite}).*${videoPath}$`, assertions: withVideo },
        { matchingUrlPattern: `^(?!${fontSite})(?!.*(?:/search/|${videoPath}$)).*$`, assertions: shared },
        { matchingUrlPattern: `^(?=${fontSite})(?!.*/search/).*$`, assertions: withFonts(shared) },
        { matchingUrlPattern: `^(?!${fontSite}).*/search/`, assertions: search },
        { matchingUrlPattern: `^(?=${fontSite}).*/search/`, assertions: withFonts(search) },
      ],
    },
    upload: {
      target: 'filesystem',
      outputDir: '.lighthouseci/reports',
    },
  },
};
