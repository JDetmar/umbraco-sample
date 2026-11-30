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

export default async function globalSetup() {
  for (const [path, ready] of [['/health/index', () => true], ...conditions]) {
    let last = '';
    while (true) {
      try {
        const response = await fetch(base + path);
        last = `${response.status}`;
        if (response.ok && ready(await response.text())) break;
      } catch (error) {
        last = String(error);
      }
      if (Date.now() > deadline) throw new Error(`${path} was not complete within three minutes (last: ${last}).`);
      await new Promise((resolve) => setTimeout(resolve, 500));
    }
  }
}
