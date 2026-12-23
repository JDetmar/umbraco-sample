// The multi-site host's seed content as uSync files (docs/multi-site.md). Each site's content is a module of its own,
// `scripts/sites/<name>.mjs`, named by the site; the generator finds every module in that folder, so a new site adds a
// file and edits none here. Today's two sites are small and fictional: each has its own root with a home page, site
// settings, an about page, a news listing with two articles, a search page and a page-not-found page, and a media folder.
// Everything is synthetic and generic (ES-027). Deterministic, like the flagship's generator (scripts/sample-content.mjs),
// whose builders it reuses: scripts/test/multisite-content.test.mjs checks that the committed files are exactly what it
// returns. Run `node scripts/multisite-content.mjs` after editing a site's module.
import { readdirSync, writeFileSync, unlinkSync, mkdirSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { pathToFileURL } from 'node:url';
import { build, key, json, xmlText, GOVERNANCE, SCHEMA_USYNC } from './sample-content.mjs';
import { mediaFile } from './media-item.mjs';

const REPOSITORY = join(dirname(new URL(import.meta.url).pathname), '..');
/** The multi-site host's own uSync folder: its content and media. */
export const MULTISITE_USYNC = join(REPOSITORY, 'src/UmbracoSample.MultiSite/uSync/v17');
/** The folder of site modules, one `<name>.mjs` per site. */
export const SITES_FOLDER = join(REPOSITORY, 'scripts/sites');
/** The multi-site host's seed media root: a media item's file at `/media/<path>` is `<root>/<path>`. */
export const SEED_MEDIA = join(REPOSITORY, 'src/UmbracoSample.MultiSite/SeedMedia');
const CREATED = '2026-12-01T00:00:00';
const ROOT_PARENT = '00000000-0000-0000-0000-000000000000';
/** A site name is a hostname label (ADR 0026). */
const SITE_NAME = /^[a-z0-9]+(-[a-z0-9]+)*$/;

/**
 * The site modules in `folder`, ordered by their `sort`. Each module exports `site` (`title`, `marker`, an integer
 * `sort` and whatever its `write` uses) and `write(b)`. A module that breaks these rules, or a `sort` two modules share,
 * stops the generator with the file named: a site is never skipped.
 */
export async function loadSites(folder = SITES_FOLDER) {
  const sites = [];
  for (const file of readdirSync(folder).filter((f) => f.endsWith('.mjs')).sort()) {
    const name = file.slice(0, -'.mjs'.length);
    if (!SITE_NAME.test(name)) throw new Error(`${file}: the site name ${name} is not a hostname label`);
    const module = await import(pathToFileURL(join(folder, file)).href);
    const { site, write } = module;
    if (typeof site !== 'object' || site === null) throw new Error(`${file}: exports no site`);
    if (typeof site.title !== 'string' || !site.title) throw new Error(`${file}: site has no title`);
    if (typeof site.marker !== 'string' || !site.marker) throw new Error(`${file}: site has no marker`);
    if (!Number.isInteger(site.sort)) throw new Error(`${file}: site has no integer sort`);
    if (typeof write !== 'function') throw new Error(`${file}: exports no write function`);
    const same = sites.find((other) => other.sort === site.sort);
    if (same) throw new Error(`${same.name}.mjs and ${file} both have sort ${site.sort}`);
    sites.push({ ...site, name, write });
  }
  return sites.sort((a, b) => a.sort - b.sort);
}

/** The stable keys of a site's root, media folder and not-found page, which the host's configuration names. */
export const siteKeys = (site) => ({
  root: key(`multisite/${site}/root`),
  media: key(`multisite/${site}/media`),
  notFound: key(`multisite/${site}/not-found`),
});

/**
 * Every file the generator owns, with its text. Each site module's `write(b)` gets a builder scoped to its site: the
 * shared builders, its name, sort and keys, and the helpers below.
 */
export async function generate(schemaRoot, { sites = SITES_FOLDER, seedMedia = SEED_MEDIA } = {}) {
  const g = build(schemaRoot);
  const { blockList, rich, doc, docs, image, content, gov, files } = g;

  for (const loaded of await loadSites(sites)) {
    const { name, sort } = loaded;
    const keys = siteKeys(name);
    const k = (path) => key(`multisite/${name}/${path}`);
    const pascal = loaded.title.replace(/[^A-Za-z0-9]+/g, '');
    const add = (path, text) => {
      if (files.has(path)) throw new Error(`${name}.mjs writes ${path} twice`);
      files.set(path, text);
    };

    /** The site's media folder, at the root of the media tree, keyed as `Site:Roots` names it. */
    const mediaFolder = () => add(`Media/${name}-media.config`, `﻿<?xml version="1.0" encoding="utf-8"?>
<Media Key="${keys.media}" Alias="${xmlText(loaded.title)}" Level="1">
  <Info>
    <Parent Key="${ROOT_PARENT}"></Parent>
    <Path>/${pascal}</Path>
    <Trashed>false</Trashed>
    <ContentType>Folder</ContentType>
    <CreateDate>${CREATED}</CreateDate>
    <NodeName Default="${xmlText(loaded.title)}" />
    <SortOrder>${sort}</SortOrder>
  </Info>
  <Properties />
</Media>`);

    /**
     * An image media item in the site's media folder, for the PNG or JPEG at `path` under the seed media root. It records
     * the file's pixel size, byte size and extension, as an upload would, and is keyed by its path, so `image(owner, path)`
     * picks it.
     */
    const imageItem = ({ path, name: itemName, alt, sort: itemSort }) => {
      const file = mediaFile(seedMedia, path);
      const props = {
        altText: alt,
        umbracoBytes: String(file.bytes),
        umbracoExtension: file.extension,
        umbracoFile: json({ src: file.src, crops: [] }),
        umbracoHeight: String(file.height),
        umbracoWidth: String(file.width),
      };
      const xml = Object.entries(props).map(([p, v]) => `    <${p}>\n      <Value><![CDATA[${v}]]></Value>\n    </${p}>\n`).join('');
      const slug = itemName.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '');
      add(`Media/${name}-${slug}.config`, `﻿<?xml version="1.0" encoding="utf-8"?>
<Media Key="${key(`media/${path}`)}" Alias="${xmlText(itemName)}" Level="2">
  <Info>
    <Parent Key="${keys.media}">${xmlText(loaded.title)}</Parent>
    <Path>/${pascal}/${itemName.replace(/[^A-Za-z0-9]+/g, '')}</Path>
    <Trashed>false</Trashed>
    <ContentType>Image</ContentType>
    <CreateDate>${CREATED}</CreateDate>
    <NodeName Default="${xmlText(itemName)}" />
    <SortOrder>${itemSort}</SortOrder>
  </Info>
  <Properties>
${xml}  </Properties>
</Media>`);
    };

    /**
     * The pages every sample site has: a home page, site settings, an about page, a news listing with the site's
     * articles, a search page and a page-not-found page, and the media folder.
     */
    const standardPages = (site) => {
      const pages = { about: k('about'), news: k('news'), search: k('search'), settings: k('settings') };
      const page = (file, title, path, pageSort, extra) => ({ file: `${name}-${file}`, title, parent: keys.root, parentName: site.title, path: `/${pascal}/${path}`, level: 2, sort: pageSort, ...extra });

      content({
        file: `${name}-home`, k: keys.root, title: site.title, parent: ROOT_PARENT, parentName: '', path: `/${pascal}`, level: 1, sort, type: 'home', template: 'Home',
        props: {
          // Each site's home page is owned by the unattended administrator, so every page has an owner by inheritance.
          contentOwner: GOVERNANCE.admin,
          title: site.title,
          metaDescription: site.intro,
          blocks: blockList(`multisite/${name}/home`, [
            ['heroBlock', { heading: site.title, intro: site.intro, link: [doc('About us', pages.about)] }],
            ['contentListBlock', { heading: 'Latest news', source: ['Latest articles'], layout: ['Cards'], count: 3 }],
          ]),
        },
      });

      content({
        ...page('settings', 'Site settings', 'SiteSettings', 0), k: pages.settings, type: 'siteSettings', template: null,
        props: {
          primaryNavigation: blockList(`multisite/${name}/settings/navigation`, [
            ['navItem', { label: 'About', link: [doc('About us', pages.about)] }],
            ['navItem', { label: 'News', link: [doc('News', pages.news)] }],
          ]),
          utilityLinks: docs(['Search', pages.search]),
          footerLinks: docs(['About us', pages.about], ['News', pages.news]),
          noticeText: 'This is a sample site. Every page holds synthetic content.',
          noticeLink: [doc('About this sample', pages.about)],
          copyright: `${site.title} is fictional. All content is synthetic.`,
        },
      });

      content({
        ...page('about', 'About us', 'AboutUs', 1), k: pages.about, type: 'contentPage', template: 'ContentPage',
        props: {
          // Each site's about page was last reviewed long ago, so it is overdue on any day.
          ...gov, lastReviewed: GOVERNANCE.reviewed(GOVERNANCE.longAgo), title: 'About us', metaDescription: site.about,
          blocks: blockList(`multisite/${name}/about`, [['richTextBlock', { text: rich(`<p>${site.about}</p>`) }]]),
        },
      });

      content({
        ...page('news', 'News', 'News', 2), k: pages.news, type: 'articleListing', template: 'ArticleListing',
        props: { ...gov, reviewCycle: GOVERNANCE.cycle(24), title: 'News', intro: `News from the ${site.title}, newest first.`, metaDescription: '' },
      });
      site.articles.forEach(([title, type, date], i) => {
        const slug = title.replace(/[^A-Za-z0-9]+/g, '');
        content({
          file: `${name}-article-${i + 1}`, k: k(`article/${i}`), title, parent: pages.news, parentName: 'News', path: `/${pascal}/News/${slug}`, level: 3, sort: i, type: 'article', template: 'Article',
          props: {
            ...gov, title, articleType: JSON.stringify([type], null, 2), publishDate: `${date}T00:00:00`,
            summary: `A synthetic summary of “${title}”, written for the ${site.title}.`,
            blocks: blockList(`multisite/${name}/article/${i}`, [['richTextBlock', { text: rich(`<p>The body of “${title}”. Every word is synthetic, and only this site mentions ${site.marker}s.</p>`) }]]),
          },
        });
      });

      content({
        ...page('search', 'Search', 'Search', 3), k: pages.search, type: 'searchResults', template: 'SearchResults',
        props: { ...gov, hideFromSearch: '', title: 'Search', intro: `Search every page of the ${site.title}.` },
      });

      content({
        ...page('page-not-found', 'Page not found', 'PageNotFound', 4), k: keys.notFound, type: 'contentPage', template: 'ContentPage',
        props: {
          ...gov, hideFromSearch: '1', hideFromSitemap: '1', title: 'Page not found', metaDescription: 'Shown when no page matches the address.',
          blocks: blockList(`multisite/${name}/not-found`, [['richTextBlock', { text: rich('<p>The page you asked for does not exist or has moved. Start again from the home page.</p>') }]]),
        },
      });

      mediaFolder();
    };

    loaded.write({ content, blockList, rich, doc, docs, image, gov, GOVERNANCE, name, sort, keys, k, mediaFolder, imageItem, standardPages });
  }
  return files;
}

// Run directly: node scripts/multisite-content.mjs, to write the files and remove site files it no longer makes.
if (import.meta.url === `file://${process.argv[1]}`) {
  const files = await generate(SCHEMA_USYNC);
  for (const folder of ['Content', 'Media']) {
    mkdirSync(join(MULTISITE_USYNC, folder), { recursive: true });
    for (const name of readdirSync(join(MULTISITE_USYNC, folder))) {
      if (!files.has(`${folder}/${name}`)) unlinkSync(join(MULTISITE_USYNC, folder, name));
    }
  }
  for (const [path, text] of files) writeFileSync(join(MULTISITE_USYNC, path), text);
  console.log(`${files.size} files`);
}
