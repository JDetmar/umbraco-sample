import http from 'node:http';

// Waits until the index holds every fixture article and office and the pages that list them, related insights
// included, are complete (docs/components/articles.md, "Index fields"). Umbraco fills its Examine index in the
// background after the first-boot import, so a test that starts too early would see a partial listing. ES-043: a
// bounded wait on an observable condition, which fails with what it last saw.
const base = (process.env.E2E_BASE_URL ?? 'http://localhost:43835').replace(/\/$/, '');

// About a minute after a cold boot Umbraco rebuilds every Examine index, emptying it for a few seconds; a test that
// runs then sees empty listings, finders and searches. The site reports when that start-up rebuild has finished on
// /health/index (200 then, 503 before), so this waits for it rather than for a fixed time: on a site that has been up a
// while it answers at once.
const deadline = Date.now() + 180_000;

const conditions = [
  ['/fixture-articles/', (html) => html.includes('<p class="c-listing__count">15 articles')],
  ['/fixture-minimal/', (html) => (html.match(/<h3 class="c-article-card__title">/g) ?? []).length === 3],
  ['/fixture-offices/', (html) => html.includes('<p class="c-listing__count">12 offices</p>')],
  // Four articles pick this industry; it shows the newest three as related insights.
  ['/fixture-expertise/manufacturing/', (html) => (html.match(/<h3 class="c-article-card__title">/g) ?? []).length === 3],
  // The sample site's listing and finder.
  ['/news-and-insights/', (html) => html.includes('<p class="c-listing__count">20 articles')],
  ['/offices/', (html) => html.includes('<p class="c-listing__count">25 offices</p>')],
  // Site search reads the same index; this fixture holds its word in a rich text block.
  ['/search/?q=magnetar', (html) => html.includes('href="/fixture-search-body/"')],
];

// The multi-site host (docs/multi-site.md) runs its own index: each site's home page lists its two articles once it is
// complete. Its hostnames are absolute URLs; the flagship's paths are relative to the base.
const multiSiteBase = (site) => `http://${site}.localhost:${process.env.E2E_MULTISITE_PORT ?? '43836'}`;
for (const site of ['site-a', 'site-b']) {
  conditions.push(
    [multiSiteBase(site) + '/health/index', () => true],
    [multiSiteBase(site) + '/', (html) => (html.match(/<h3 class="c-article-card__title">/g) ?? []).length === 2],
  );
}

// Node does not resolve *.localhost the way browsers do, so a multi-site URL is fetched from the flagship's host (this
// machine, or the Docker host on macOS) with the site's hostname in the Host header.
function get(url) {
  const target = new URL(url);
  if (!target.hostname.endsWith('.localhost')) return fetch(url).then(async (r) => ({ ok: r.ok, status: r.status, text: await r.text() }));
  return new Promise((resolve, reject) => {
    const request = http.get(
      { host: new URL(base).hostname, port: target.port, path: target.pathname + target.search, headers: { host: target.host }, timeout: 10_000 },
      (response) => {
        let body = '';
        response.setEncoding('utf8');
        response.on('data', (chunk) => (body += chunk));
        response.on('end', () => resolve({ ok: response.statusCode >= 200 && response.statusCode < 300, status: response.statusCode, text: body }));
      },
    );
    request.on('timeout', () => request.destroy(new Error('timed out')));
    request.on('error', reject);
  });
}

export default async function globalSetup() {
  for (const [path, ready] of [['/health/index', () => true], ...conditions]) {
    let last = '';
    while (true) {
      try {
        const response = await get(path.startsWith('http') ? path : base + path);
        last = `${response.status}`;
        if (response.ok && ready(response.text)) break;
      } catch (error) {
        last = String(error);
      }
      if (Date.now() > deadline) throw new Error(`${path} was not complete within three minutes (last: ${last}).`);
      await new Promise((resolve) => setTimeout(resolve, 500));
    }
  }
}
