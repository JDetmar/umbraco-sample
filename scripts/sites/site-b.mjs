// site-b's seed content (docs/multi-site.md): the file name is the site name, the first label of its hostname (ADR 0026).
// `scripts/multisite-content.mjs` finds this module, and `write` writes its pages and media with the shared builder.
// Every word is synthetic (ES-027). Run `node scripts/multisite-content.mjs` after editing.

/**
 * The site. `sort` places its root and media folder among the sites and is unique to it. `marker` is a word no other site
 * uses, so the integration tests can show that search and listings never cross sites.
 */
export const site = {
  sort: 1,
  title: 'Sample Cycling Club',
  intro: 'A fictional cycling club. Every page of this site is synthetic.',
  about: 'The Sample Cycling Club is an invented club for people who ride together at weekends.',
  marker: 'tandem',
  articles: [
    ['Riding a tandem for the first time', 'Insight', '2026-10-02'],
    ['Winter route map published', 'News release', '2026-10-16'],
  ],
};

/** Writes the site's files: the standard pages and its media folder. */
export const write = (b) => b.standardPages(site);
