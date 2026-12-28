import { baseUrl, multiSitePort } from '../target.cjs';

/**
 * The page header fixtures (docs/components/page-header.md): centred with every field on a white photograph, the title
 * alone on it, a hidden title on a patterned one, and a background video, as a visitor who asks for reduced motion sees
 * it: the still image and the control (page-header-video.spec.mjs and visual-states.spec.mjs have the video itself). Each
 * is also checked in every other theme, below.
 */
const pageHeaderPages = [
  { name: 'fixture-page-header-on-image', path: '/fixture-page-header-on-image/' },
  { name: 'fixture-page-header-title-only', path: '/fixture-page-header-title-only/' },
  { name: 'fixture-page-header-hidden-title', path: '/fixture-page-header-hidden-title/' },
  { name: 'fixture-page-header-video', path: '/fixture-page-header-video/', reducedMotion: true },
];

// Pages under test: the synthetic seed content (ES-027). Fixture pages exist only in Development and CI.
export const pages = [
  { name: 'home', path: '/' },
  { name: 'fixture-empty', path: '/fixture-empty/' },
  { name: 'fixture-minimal', path: '/fixture-minimal/' },
  { name: 'fixture-maximal', path: '/fixture-maximal/' },
  // The page header's title-on-image layouts (docs/components/page-header.md), one per page.
  ...pageHeaderPages,
  // The site's own not-found page (DEV-012), answered with 404 for any unknown address.
  { name: 'not-found', path: '/this-page-does-not-exist/' },
];

// Articles (docs/components/articles.md): the listing, a filtered listing and one article.
export const listingPage = { name: 'article-listing', path: '/fixture-articles/' };
export const articlePage = { name: 'article', path: '/fixture-articles/designing-forms-everyone-can-finish/' };
pages.push(listingPage, { name: 'article-listing-filtered', path: '/fixture-articles/?type=insight&topic=content-design' }, articlePage);

// People and offices (docs/components/people.md, leadership.md, office-finder.md).
export const leadershipPage = { name: 'leadership', path: '/fixture-leadership/' };
export const leadershipWithoutPhotosPage = { name: 'leadership-without-photos', path: '/fixture-leadership-without-photos/' };
// One group, whose first person has no photo: the layout stability test covers the square that keeps the names in line.
export const leadershipSinglePage = { name: 'leadership-single', path: '/fixture-leadership-single/' };
export const bioPage = { name: 'bio', path: '/people/alex-example/' };
export const finderPage = { name: 'office-finder', path: '/fixture-offices/' };
export const officePage = { name: 'office', path: '/fixture-offices/northbridge-office/' };
pages.push(leadershipPage, leadershipWithoutPhotosPage, leadershipSinglePage, bioPage, finderPage, officePage);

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
// serves the flagship on one *.localhost hostname per other theme, such as harbour.localhost. A fast test
// (SiteThemeTests) keeps these lists, the AppHost's and the host's themes the same.
export const flagshipTheme = 'spruce';
export const otherThemes = ['plain', 'heather', 'harbour'];
export const themes = [flagshipTheme, ...otherThemes];
const flagshipBase = new URL(baseUrl);
/** A flagship page in a theme: the page itself for spruce, else the same page on that theme's hostname. */
export const themeUrl = (theme, path = '/') =>
  theme === flagshipTheme ? path : `${flagshipBase.protocol}//${theme}.localhost${flagshipBase.port ? `:${flagshipBase.port}` : ''}${path}`;
/** A baseline's name in a theme: spruce keeps the original names. */
export const themedName = (theme, name) => (theme === flagshipTheme ? name : `${theme}-${name}`);

// In every other theme: a visual baseline and an axe scan of the page with every page block, of the form and of the
// page header on an image, whose overlay strength and text colour are the theme's (visual.spec.mjs,
// accessibility.spec.mjs); visual-states.spec.mjs adds the states a reader opens.
for (const theme of otherThemes) {
  pages.push(
    { name: themedName(theme, 'fixture-maximal'), path: themeUrl(theme, '/fixture-maximal/'), theme },
    { name: themedName(theme, 'fixture-form'), path: themeUrl(theme, formPage.path), theme },
    ...pageHeaderPages.map((page) => ({ ...page, name: themedName(theme, page.name), path: themeUrl(theme, page.path), theme })),
  );
}

// And an axe scan, without a baseline, of one page of every other template the flagship has, so the components that
// are not page blocks (listing filters and paging, article, people, office finder and office, search, landing, service
// and industry, and the site's own not-found page) are scanned in every theme too, as are the empty and minimal fixtures.
// The sample site's pages use the same templates. Their layout varies by theme only through the same tokens, so they
// need no baseline per theme.
export const templatePages = [
  { name: 'home', path: '/' },
  { name: 'fixture-empty', path: '/fixture-empty/' },
  { name: 'fixture-minimal', path: '/fixture-minimal/' },
  { name: 'not-found', path: '/this-page-does-not-exist/' },
  listingPage,
  { name: 'article-listing-filtered', path: '/fixture-articles/?type=insight&topic=content-design' },
  articlePage,
  leadershipPage,
  bioPage,
  finderPage,
  officePage,
  landingPage,
  servicePage,
  industryPage,
  searchResultsPage,
  searchNoResultsPage,
];
export const themedScanPages = otherThemes.flatMap((theme) =>
  templatePages.map(({ name, path }) => ({ name: themedName(theme, name), path: themeUrl(theme, path), theme })),
);

// The multi-site host (docs/multi-site.md, ADR 0024): each site on its own *.localhost hostname, served by its own
// instance under `make run` (on the port target.cjs gives). Absolute URLs, so axe and the visual baselines cover both
// hosts.
export { multiSitePort };
export const siteUrl = (site, path = '/') => `http://${site}.localhost:${multiSitePort}${path}`;
export const multiSites = [
  // Titles and articles as seeded by scripts/multisite-content.mjs.
  { site: 'site-a', title: 'Example Garden Society', theme: 'heather', article: '/news/planning-a-marigold-border/', articles: ['Planning a marigold border', 'Spring seed swap announced'] },
  { site: 'site-b', title: 'Sample Cycling Club', theme: 'harbour', article: '/news/riding-a-tandem-for-the-first-time/', articles: ['Riding a tandem for the first time', 'Winter route map published'] },
];
// Each page, the not-found page too, wears its site's theme, chosen by hostname.
for (const { site, theme, article } of multiSites) {
  pages.push(
    { name: `${site}-home`, path: siteUrl(site), theme },
    { name: `${site}-news`, path: siteUrl(site, '/news/'), theme },
    { name: `${site}-article`, path: siteUrl(site, article), theme },
    { name: `${site}-not-found`, path: siteUrl(site, '/this-page-does-not-exist/'), theme },
  );
}
