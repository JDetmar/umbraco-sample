// Pages under test: the synthetic seed content (ES-027). Fixture pages exist only in Development and CI.
export const pages = [
  { name: 'home', path: '/' },
  { name: 'fixture-empty', path: '/fixture-empty/' },
  { name: 'fixture-minimal', path: '/fixture-minimal/' },
  { name: 'fixture-maximal', path: '/fixture-maximal/' },
  // The site's own not-found page (DEV-012), answered with 404 for any unknown address.
  { name: 'not-found', path: '/this-page-does-not-exist/' },
];

// Articles (docs/components/articles.md): the listing, a filtered listing and one article.
export const listingPage = { name: 'article-listing', path: '/fixture-articles/' };
export const articlePage = { name: 'article', path: '/fixture-articles/designing-forms-everyone-can-finish/' };
pages.push(listingPage, { name: 'article-listing-filtered', path: '/fixture-articles/?type=insight&topic=content-design' }, articlePage);

// People and offices (docs/components/people.md, leadership.md, office-finder.md).
export const leadershipPage = { name: 'leadership', path: '/fixture-leadership/' };
export const bioPage = { name: 'bio', path: '/people/alex-example/' };
export const finderPage = { name: 'office-finder', path: '/fixture-offices/' };
pages.push(leadershipPage, bioPage, finderPage);

// Landing, service and industry pages (docs/components/landing.md, service-and-industry.md).
export const landingPage = { name: 'landing', path: '/fixture-expertise/' };
export const servicePage = { name: 'service', path: '/fixture-expertise/risk-advisory/' };
export const industryPage = { name: 'industry', path: '/fixture-expertise/manufacturing/' };
pages.push(landingPage, servicePage, industryPage);

// Site search (docs/components/search.md): results, no results and the empty search page.
export const searchPage = { name: 'search', path: '/search/' };
export const searchResultsPage = { name: 'search-results', path: '/search/?q=synthetic' };
export const searchNoResultsPage = { name: 'search-no-results', path: '/search/?q=zzyzx' };
pages.push(searchPage, searchResultsPage, searchNoResultsPage);

// The sample site (docs/sample-site.md): one page of each type, for axe and a visual baseline each.
export const sample = {
  landing: { name: 'sample-landing', path: '/enterprise-advisory/' },
  industry: { name: 'sample-industry', path: '/enterprise-advisory/financial-services/' },
  service: { name: 'sample-service', path: '/enterprise-advisory/risk-and-compliance/' },
  content: { name: 'sample-content-page', path: '/our-story/' },
  mediaCentre: { name: 'sample-media-centre', path: '/media-centre/' },
  listing: { name: 'sample-listing', path: '/news-and-insights/' },
  article: { name: 'sample-article', path: '/news-and-insights/five-questions-to-ask-before-a-transformation/' },
  leadership: { name: 'sample-leadership', path: '/leadership/' },
  offices: { name: 'sample-offices', path: '/offices/' },
  careers: { name: 'sample-careers', path: '/careers/' },
};
pages.push(...Object.values(sample));

// The lead form's fixture. Locally and in CI the form is on and posts to the in-memory MAP stub.
export const formPage = { name: 'fixture-form', path: '/fixture-form/' };
pages.push(formPage);

// Every theme (docs/themes.md). The flagship's own pages above wear spruce. Under `make run` and in CI the AppHost also
// serves the flagship on one *.localhost hostname per other theme, such as harbour.localhost, so the page with every
// component and the form are scanned and compared in every theme too; visual-states.spec.mjs does the same for the
// states a reader opens. A fast test (SiteThemeTests) keeps these lists, the AppHost's and the host's themes the same.
export const flagshipTheme = 'spruce';
export const otherThemes = ['plain', 'heather', 'harbour'];
export const themes = [flagshipTheme, ...otherThemes];
const flagshipPort = new URL(process.env.E2E_BASE_URL ?? 'http://localhost:43835').port || '80';
/** A flagship page in a theme: the page itself for spruce, else the same page on that theme's hostname. */
export const themeUrl = (theme, path = '/') => (theme === flagshipTheme ? path : `http://${theme}.localhost:${flagshipPort}${path}`);
/** A baseline's name in a theme: spruce keeps the original names. */
export const themedName = (theme, name) => (theme === flagshipTheme ? name : `${theme}-${name}`);
for (const theme of otherThemes) {
  pages.push(
    { name: themedName(theme, 'fixture-maximal'), path: themeUrl(theme, '/fixture-maximal/') },
    { name: themedName(theme, 'fixture-form'), path: themeUrl(theme, formPage.path) },
  );
}

// The multi-site host (docs/multi-site.md, ADR 0024): each site on its own *.localhost hostname, served by its own
// instance under `make run` (port 43836). Absolute URLs, so axe and the visual baselines cover both hosts.
export const multiSitePort = process.env.E2E_MULTISITE_PORT ?? '43836';
export const siteUrl = (site, path = '/') => `http://${site}.localhost:${multiSitePort}${path}`;
export const multiSites = [
  // Titles and articles as seeded by scripts/multisite-content.mjs.
  { site: 'site-a', title: 'Example Garden Society', theme: 'heather', article: '/news/planning-a-marigold-border/', articles: ['Planning a marigold border', 'Spring seed swap announced'] },
  { site: 'site-b', title: 'Sample Cycling Club', theme: 'harbour', article: '/news/riding-a-tandem-for-the-first-time/', articles: ['Riding a tandem for the first time', 'Winter route map published'] },
];
for (const { site, article } of multiSites) {
  pages.push(
    { name: `${site}-home`, path: siteUrl(site) },
    { name: `${site}-news`, path: siteUrl(site, '/news/') },
    { name: `${site}-article`, path: siteUrl(site, article) },
    { name: `${site}-not-found`, path: siteUrl(site, '/this-page-does-not-exist/') },
  );
}
