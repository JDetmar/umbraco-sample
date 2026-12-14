// The multi-site host's seed content as uSync files (docs/multi-site.md): two small fictional sites, site-a and site-b,
// each its own root with a home page, site settings, an about page, a news listing with two articles, a search page and a
// page-not-found page, and a media folder. Everything is synthetic and generic (ES-027). Pure and deterministic, like
// the flagship's generator (scripts/sample-content.mjs), whose builders it reuses: scripts/test/multisite-content.test.mjs
// checks that the committed files are exactly what it returns. Run `node scripts/multisite-content.mjs` after editing.
import { readdirSync, writeFileSync, unlinkSync, mkdirSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { build, key, GOVERNANCE, SCHEMA_USYNC } from './sample-content.mjs';

const REPOSITORY = join(dirname(new URL(import.meta.url).pathname), '..');
/** The multi-site host's own uSync folder: its content and media. */
export const MULTISITE_USYNC = join(REPOSITORY, 'src/UmbracoSample.MultiSite/uSync/v17');
const CREATED = '2026-12-01T00:00:00';

/**
 * The sites. `name` is the site name, the first label of its hostname (ADR 0026), which also prefixes each file. Each
 * site has a word no other site uses (`marker`), so the integration tests can show that search and listings never cross
 * sites.
 */
export const SITES = [
  {
    name: 'site-a',
    title: 'Example Garden Society',
    intro: 'A fictional gardening society. Every page of this site is synthetic.',
    about: 'The Example Garden Society is an invented club for people who grow things in small spaces.',
    marker: 'marigold',
    articles: [
      ['Planning a marigold border', 'Insight', '2026-10-01'],
      ['Spring seed swap announced', 'News release', '2026-10-15'],
    ],
  },
  {
    name: 'site-b',
    title: 'Sample Cycling Club',
    intro: 'A fictional cycling club. Every page of this site is synthetic.',
    about: 'The Sample Cycling Club is an invented club for people who ride together at weekends.',
    marker: 'tandem',
    articles: [
      ['Riding a tandem for the first time', 'Insight', '2026-10-02'],
      ['Winter route map published', 'News release', '2026-10-16'],
    ],
  },
];

/** The stable keys of a site's root, media folder and not-found page, which the host's configuration names. */
export const siteKeys = (site) => ({
  root: key(`multisite/${site}/root`),
  media: key(`multisite/${site}/media`),
  notFound: key(`multisite/${site}/not-found`),
});

/** Every file the generator owns, with its text. */
export function generate(schemaRoot) {
  const g = build(schemaRoot);
  const { blockList, rich, doc, docs, content, gov, files } = g;

  SITES.forEach((site, index) => {
    const { root, media, notFound } = siteKeys(site.name);
    const k = (path) => key(`multisite/${site.name}/${path}`);
    const pascal = site.title.replace(/[^A-Za-z0-9]+/g, '');
    const keys = { about: k('about'), news: k('news'), search: k('search'), settings: k('settings') };
    const page = (file, title, path, sort, extra) => ({ file: `${site.name}-${file}`, title, parent: root, parentName: site.title, path: `/${pascal}/${path}`, level: 2, sort, ...extra });

    content({
      file: `${site.name}-home`, k: root, title: site.title, parent: '00000000-0000-0000-0000-000000000000', parentName: '', path: `/${pascal}`, level: 1, sort: index, type: 'home', template: 'Home',
      props: {
        // Each site's home page is owned by the unattended administrator, so every page has an owner by inheritance.
        contentOwner: GOVERNANCE.admin,
        title: site.title,
        metaDescription: site.intro,
        blocks: blockList(`multisite/${site.name}/home`, [
          ['heroBlock', { heading: site.title, intro: site.intro, link: [doc('About us', keys.about)] }],
          ['contentListBlock', { heading: 'Latest news', source: ['Latest articles'], layout: ['Cards'], count: 3 }],
        ]),
      },
    });

    content({
      ...page('settings', 'Site settings', 'SiteSettings', 0), k: keys.settings, type: 'siteSettings', template: null,
      props: {
        primaryNavigation: blockList(`multisite/${site.name}/settings/navigation`, [
          ['navItem', { label: 'About', link: [doc('About us', keys.about)] }],
          ['navItem', { label: 'News', link: [doc('News', keys.news)] }],
        ]),
        utilityLinks: docs(['Search', keys.search]),
        footerLinks: docs(['About us', keys.about], ['News', keys.news]),
        noticeText: 'This is a sample site. Every page holds synthetic content.',
        noticeLink: [doc('About this sample', keys.about)],
        copyright: `${site.title} is fictional. All content is synthetic.`,
      },
    });

    content({
      ...page('about', 'About us', 'AboutUs', 1), k: keys.about, type: 'contentPage', template: 'ContentPage',
      props: {
        // Each site's about page was last reviewed long ago, so it is overdue on any day.
        ...gov, lastReviewed: GOVERNANCE.reviewed(GOVERNANCE.longAgo), title: 'About us', metaDescription: site.about,
        blocks: blockList(`multisite/${site.name}/about`, [['richTextBlock', { text: rich(`<p>${site.about}</p>`) }]]),
      },
    });

    content({
      ...page('news', 'News', 'News', 2), k: keys.news, type: 'articleListing', template: 'ArticleListing',
      props: { ...gov, reviewCycle: GOVERNANCE.cycle(24), title: 'News', intro: `News from the ${site.title}, newest first.`, metaDescription: '' },
    });
    site.articles.forEach(([title, type, date], i) => {
      const slug = title.replace(/[^A-Za-z0-9]+/g, '');
      content({
        file: `${site.name}-article-${i + 1}`, k: k(`article/${i}`), title, parent: keys.news, parentName: 'News', path: `/${pascal}/News/${slug}`, level: 3, sort: i, type: 'article', template: 'Article',
        props: {
          ...gov, title, articleType: JSON.stringify([type], null, 2), publishDate: `${date}T00:00:00`,
          summary: `A synthetic summary of “${title}”, written for the ${site.title}.`,
          blocks: blockList(`multisite/${site.name}/article/${i}`, [['richTextBlock', { text: rich(`<p>The body of “${title}”. Every word is synthetic, and only this site mentions ${site.marker}s.</p>`) }]]),
        },
      });
    });

    content({
      ...page('search', 'Search', 'Search', 3), k: keys.search, type: 'searchResults', template: 'SearchResults',
      props: { ...gov, hideFromSearch: '', title: 'Search', intro: `Search every page of the ${site.title}.` },
    });

    content({
      ...page('page-not-found', 'Page not found', 'PageNotFound', 4), k: notFound, type: 'contentPage', template: 'ContentPage',
      props: {
        ...gov, hideFromSearch: '1', hideFromSitemap: '1', title: 'Page not found', metaDescription: 'Shown when no page matches the address.',
        blocks: blockList(`multisite/${site.name}/not-found`, [['richTextBlock', { text: rich('<p>The page you asked for does not exist or has moved. Start again from the home page.</p>') }]]),
      },
    });

    files.set(`Media/${site.name}-media.config`, `﻿<?xml version="1.0" encoding="utf-8"?>
<Media Key="${media}" Alias="${site.title}" Level="1">
  <Info>
    <Parent Key="00000000-0000-0000-0000-000000000000"></Parent>
    <Path>/${pascal}</Path>
    <Trashed>false</Trashed>
    <ContentType>Folder</ContentType>
    <CreateDate>${CREATED}</CreateDate>
    <NodeName Default="${site.title}" />
    <SortOrder>${index}</SortOrder>
  </Info>
  <Properties />
</Media>`);
  });
  return files;
}

// Run directly: node scripts/multisite-content.mjs, to write the files and remove site files it no longer makes.
if (import.meta.url === `file://${process.argv[1]}`) {
  const files = generate(SCHEMA_USYNC);
  for (const folder of ['Content', 'Media']) {
    mkdirSync(join(MULTISITE_USYNC, folder), { recursive: true });
    for (const name of readdirSync(join(MULTISITE_USYNC, folder))) {
      if (!files.has(`${folder}/${name}`)) unlinkSync(join(MULTISITE_USYNC, folder, name));
    }
  }
  for (const [path, text] of files) writeFileSync(join(MULTISITE_USYNC, path), text);
  console.log(`${files.size} files`);
}
