// The sample site's content as uSync files (docs/sample-site.md): the pages, people, offices, articles and media items
// of "Example Advisory Group", a fictional firm. Everything is synthetic and generic (ES-027). Pure and deterministic:
// build() returns every file's text from the shared schema (ADR 0025), and scripts/test/sample-content.test.mjs checks
// that the committed files are exactly what it returns. Run `node scripts/sample-content.mjs` after editing the data.
import { createHash } from 'node:crypto';
import { readFileSync, readdirSync, writeFileSync, unlinkSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { files as seedFiles, images as seedImages, SAMPLE_VERSION } from './seed-images.mjs';
import { videos as seedVideos } from './seed-video.mjs';

const REPOSITORY = join(dirname(new URL(import.meta.url).pathname), '..');
/** The flagship's own uSync folder: its content and media. */
export const HOST_USYNC = join(REPOSITORY, 'src/UmbracoSample.Flagship/uSync/v17');
/** The shared schema every host imports first (ADR 0025): document, element, media and data types, and templates. */
export const SCHEMA_USYNC = join(REPOSITORY, 'src/UmbracoSample.Schema/uSync/Root');

const HOME = '0bf3d636-27bd-4add-884a-f93b31a1e223';
const TAXONOMY = '0396b6c0-11ad-4ffd-a434-632b7b0b8d5f';
const CONTACT = '1e8a57ba-7731-4c54-bda6-40444e01c765';
const SETTINGS = '243e5e66-e459-49f4-88f8-5c45f1f284e8';
const PEOPLE = 'fb852937-ca98-401b-9ca3-4827688ddfb3';
const REGIONS = {
  North: 'ccd99fda-235e-49c7-925d-6063daf06010',
  South: '079b49af-1e02-46ed-b020-1b1c7713f669',
  East: 'f04ba92d-a9c5-49c9-85f1-c284daddc966',
  West: '439c9a59-567a-4125-810a-a69c8253c679',
};
// The twelve people keep the keys they had as fixtures, so the fixture pages that name them still do.
const PEOPLE_KEYS = [
  'd9e5a52b-497d-4448-9617-d8ccfc6b7d99', '22164d43-e005-44a1-b6a3-007ef4dc8d74', 'edaf7aea-be51-4042-a422-1b1c98d2a9ae',
  '3ac445eb-67e8-4936-8261-8f54f3446966', '0a29750e-68f5-41eb-9ef7-207bad9840be', 'a590c4a3-2cf6-47e2-b60d-b70a0cd6fdee',
  '61a2336d-173d-4333-b65b-da4ce98d5656', 'bd409250-724a-4970-9e88-e18666ae3c9a', '615798f3-f9c8-4272-9af3-8e181f0d42f5',
  '0f99e810-ed0a-4bba-b667-1866efead54e', 'a083a8cd-ac79-499b-a6d8-244946d7f18a', '15617d7e-a4e5-4608-af41-b47de1688bad',
];
const CREATED = '2026-11-30T00:00:00';

/**
 * The seeded governance values (ADR 0018, docs/sample-site.md), shared with the multi-site generator. The owner is the
 * unattended administrator, the only user a fresh install has; a user id that no account has stands for a deleted owner,
 * whose pages count as having no owner. Last-reviewed dates are either long past, so those pages are overdue on any day,
 * or recent on a 24-month cycle, so they stay current for nearly two years; the seeded findings do not depend on the day
 * the stack runs, apart from never-reviewed pages, whose first due dates fall across their first cycle.
 */
export const GOVERNANCE = {
  admin: '-1',
  deletedUser: '999',
  cycle: (months) => json([`${months} months`]),
  reviewed: (date) => json({ date: `${date}T00:00:00+00:00`, timeZone: null }),
  longAgo: '2025-01-15',
  recently: '2026-11-20',
};

/** A stable key for a name: the first 16 bytes of its SHA-1, shaped as a version 5 UUID. */
export function key(name) {
  const bytes = createHash('sha1').update(`umbraco-sample:${name}`).digest().subarray(0, 16);
  bytes[6] = (bytes[6] & 0x0f) | 0x50;
  bytes[8] = (bytes[8] & 0x3f) | 0x80;
  const hex = bytes.toString('hex');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

const udi = (k) => `umb://document/${k.replaceAll('-', '')}`;
const slug = (name) => name.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '');
const pascal = (name) => name.replace(/[^A-Za-z0-9]+/g, ' ').trim().split(' ').map((w) => w[0].toUpperCase() + w.slice(1)).join('');
// uSync writes these characters escaped in JSON values, so the generated files read the same way as the exported ones.
const escape = (json) => json.replace(/[<>&'+]/g, (c) => `\\u${c.charCodeAt(0).toString(16).toUpperCase().padStart(4, '0')}`);
/** A JSON property value as uSync writes it; the multi-site generator uses it for image values too. */
export function json(value) {
  return escape(JSON.stringify(value, null, 2));
}
/** Text for an XML attribute or element: a node's name can hold any character, unlike the values, which are CDATA. */
export const xmlText = (text) => text.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;').replaceAll('"', '&quot;');
const cdata = (text) => `<![CDATA[${text}]]>`;

/**
 * Reads the schema the content uses: element and document type keys by alias, template keys by alias, and the
 * property aliases each type has, its compositions' included, so a property the type lacks is refused.
 */
function schema(schemaRoot) {
  const read = (folder, pattern) =>
    Object.fromEntries(readdirSync(join(schemaRoot, folder)).map((file) => readFileSync(join(schemaRoot, folder, file), 'utf8').match(pattern)).filter(Boolean).map((m) => [m[2], m[1]]));
  const own = {};
  const compositions = {};
  for (const file of readdirSync(join(schemaRoot, 'ContentTypes'))) {
    const text = readFileSync(join(schemaRoot, 'ContentTypes', file), 'utf8');
    const alias = text.match(/<ContentType Key="[^"]+" Alias="([^"]+)"/)?.[1];
    if (!alias) continue;
    own[alias] = [...text.matchAll(/<GenericProperty>[\s\S]*?<Alias>([^<]+)<\/Alias>/g)].map((m) => m[1]);
    compositions[alias] = [...text.matchAll(/<Composition Key="[^"]+">([^<]+)<\/Composition>/g)].map((m) => m[1]);
  }
  const properties = (alias) => new Set([...(own[alias] ?? []), ...(compositions[alias] ?? []).flatMap((c) => own[c] ?? [])]);
  return {
    types: read('ContentTypes', /<ContentType Key="([^"]+)" Alias="([^"]+)"/),
    templates: read('Templates', /<Template Key="([^"]+)" Alias="([^"]+)"/),
    properties,
  };
}

/** Refuses a value for a property the type does not have, which uSync would only warn about and drop. */
function check(properties, alias, values) {
  const known = properties(alias);
  for (const property of Object.keys(values)) {
    if (!known.has(property)) throw new Error(`${alias} has no property ${property}`);
  }
}

/** Builds every sample file: a map from the path under the uSync folder to its text. */
export function build(schemaRoot) {
  const { types, templates, properties } = schema(schemaRoot);
  const files = new Map();

  // Blocks: each block is [element alias, { property: value }]; a key follows from where it sits.
  const blockList = (owner, blocks) => {
    const items = blocks.map(([alias, values], i) => {
      const k = key(`${owner}/block/${i}/${alias}`);
      if (!types[alias]) throw new Error(`Unknown element type ${alias}`);
      check(properties, alias, values);
      return {
        contentTypeKey: types[alias],
        key: k,
        values: Object.entries(values).map(([property, value]) => ({
          alias: property,
          culture: null,
          editorAlias: null,
          segment: null,
          value: Array.isArray(value) && value[0] === 'blocks' ? blockList(`${owner}/block/${i}/${property}`, value.slice(1)) : value,
        })),
      };
    });
    return {
      contentData: items.map((item) => ({ contentTypeKey: item.contentTypeKey, key: item.key, values: item.values })),
      settingsData: [],
      expose: items.map((item) => ({ contentKey: item.key, culture: null, segment: null })),
      layout: { 'Umbraco.BlockList': items.map((item) => ({ contentKey: item.key, contentUdi: null, settingsKey: null, settingsUdi: null })) },
    };
  };
  const nested = (...blocks) => ['blocks', ...blocks];
  const rich = (markup) => ({ blocks: null, markup });
  const external = (name, url, target = null) => [{ name, target, type: 'external', unique: null, url, queryString: null }];
  const doc = (name, k) => ({ name, target: null, type: 'document', unique: k, udi: udi(k), url: null, queryString: null });
  const docs = (...links) => links.map(([name, k]) => doc(name, k));
  const image = (owner, path) => [{ key: key(`${owner}/image/${path}`), mediaKey: key(`media/${path}`), mediaTypeAlias: 'Image', crops: [], focalPoint: null }];
  const backgroundVideo = (owner, path) => [{ ...image(owner, path)[0], mediaTypeAlias: 'umbracoMediaVideo' }];
  const file = (owner, path, type = 'File') => ({ key: key(`${owner}/file/${path}`), mediaKey: key(`media/${path}`), mediaTypeAlias: type, crops: [], focalPoint: null });

  // Content nodes. Properties are written in alias order, as uSync does.
  const content = ({ file: name, k, title, parent, parentName, path, level, sort, type, template, props, published = true }) => {
    check(properties, type, props);
    const xml = Object.entries(props)
      .sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0))
      .map(([p, v]) => `    <${p}>\n      <Value>${cdata(typeof v === 'string' ? v : json(v))}</Value>\n    </${p}>\n`)
      .join('');
    const tmpl = template ? `<Template Key="${templates[template]}">${template}</Template>` : '<Template />';
    files.set(`Content/${name}.config`, `﻿<?xml version="1.0" encoding="utf-8"?>
<Content Key="${k}" Alias="${xmlText(title)}" Level="${level}">
  <Info>
    <Parent Key="${parent}">${xmlText(parentName)}</Parent>
    <Path>${path}</Path>
    <Trashed>false</Trashed>
    <ContentType>${type}</ContentType>
    <CreateDate>${CREATED}</CreateDate>
    <NodeName Default="${xmlText(title)}" />
    <SortOrder>${sort}</SortOrder>
    <Published Default="${published}" />
    <Schedule />
    ${tmpl}
  </Info>
  <Properties>
${xml}  </Properties>
</Content>`);
  };
  const gov = { contentOwner: '', reviewDate: '' };

  // Media items for the seed images and downloads (scripts/seed-images.mjs writes the files). An image carries its
  // pixel size, as an upload would, so the site can give every <img> a width and height and nothing shifts as it loads.
  // A media item is keyed by its image's stable name; its file is wherever the current version of the image lives.
  const seedImage = (path) => {
    const seed = seedImages.find((image) => image.name === path);
    if (!seed) throw new Error(`no seed image ${path}`);
    return seed;
  };
  const mediaItem = (path, name, alt, sort, type = path.endsWith('.png') ? 'Image' : 'File') => {
    const isImage = type === 'Image';
    const ext = path.split('.').pop();
    const seed = isImage ? seedImage(path) : null;
    const props = isImage
      ? { altText: alt, umbracoFile: json({ src: `/media/${seed.path}`, crops: [] }), umbracoHeight: String(seed.height), umbracoWidth: String(seed.width) }
      : { umbracoBytes: String(alt), umbracoExtension: ext, umbracoFile: `/media/${path}` };
    const xml = Object.entries(props).map(([p, v]) => `    <${p}>\n      <Value>${cdata(v)}</Value>\n    </${p}>\n`).join('');
    files.set(`Media/sample-${slug(path.split('/').pop().replace(/\.[a-z0-9]+$/, ''))}.config`, `﻿<?xml version="1.0" encoding="utf-8"?>
<Media Key="${key(`media/${path}`)}" Alias="${xmlText(name)}" Level="1">
  <Info>
    <Parent Key="00000000-0000-0000-0000-000000000000"></Parent>
    <Path>/${pascal(name)}</Path>
    <Trashed>false</Trashed>
    <ContentType>${type}</ContentType>
    <CreateDate>${CREATED}</CreateDate>
    <NodeName Default="${xmlText(name)}" />
    <SortOrder>${sort}</SortOrder>
  </Info>
  <Properties>
${xml}  </Properties>
</Media>`);
  };

  return { files, blockList, nested, rich, external, doc, docs, image, backgroundVideo, file, content, gov, mediaItem, types };
}

// ---------------------------------------------------------------------------------------------------------------
// The data. Every name, place, address, number and sentence below is invented for this sample.
// ---------------------------------------------------------------------------------------------------------------

const PEOPLE_DATA = [
  ['Alex Example', 'Chief Executive'], ['Sam Sample', 'Chief Operating Officer'], ['Jordan Example', 'Chief Financial Officer'],
  ['Riley Example', 'Chief Technology Officer'], ['Casey Example', 'General Counsel'], ['Morgan Example', 'Chief People Officer'],
  ['Taylor Sample', 'Chair of the Board'], ['Jamie Example', 'Non-executive Director'], ['Drew Sample', 'Non-executive Director'],
  ['Robin Example', 'Non-executive Director'], ['Quinn Sample', 'Senior Independent Director'], ['Avery Example', 'Company Secretary'],
];

const TOPICS = ['Strategy', 'Risk', 'Technology', 'Workforce'];

/** The people without a photo (by index): Casey Example and Avery Example. */
export const NO_PHOTO = [4, 11];

// The taxonomy's first topics, kept by hand; some sample articles use them, so their filters are not empty on dev.
const HAND_TOPICS = {
  Accessibility: '06e3d5c0-dae6-4b1a-83e8-368930a4f9fe',
  'Content design': '3f271c14-a18f-4912-b775-c01454b9a57d',
  Performance: '7f791565-0932-47ec-902d-e91f72adf91e',
  Security: '54c6cfda-564b-44a9-99f1-aef5f854c642',
};

const INDUSTRIES = [
  ['Financial services', 'Advice for banks, insurers and asset managers on growth, regulation and operations.'],
  ['Healthcare', 'Support for providers and payers improving care, cost and capacity.'],
  ['Energy and utilities', 'Guidance through the energy transition, from networks to retail.'],
  ['Public sector', 'Help for public bodies delivering better services within tight budgets.'],
  ['Retail and consumer goods', 'Ideas for brands and retailers adapting to how customers buy.'],
  ['Technology and media', 'Advice for software, platform and media businesses scaling up.'],
];
const SERVICES = [
  ['Strategy and transformation', 'Set a clear direction and turn it into a plan that people follow.'],
  ['Risk and compliance', 'Understand your risks and meet your obligations without slowing down.'],
  ['Finance and performance', 'Sharpen planning, reporting and cost control.'],
  ['Operations and supply chain', 'Make operations more resilient, efficient and transparent.'],
  ['Technology advisory', 'Choose, plan and deliver technology that serves the business.'],
  ['Mergers and acquisitions', 'Find, assess and integrate the right deals.'],
];
const WORKFORCE = [
  ['Talent acquisition', 'Find and hire the people your plans depend on.'],
  ['Leadership development', 'Grow leaders at every level of the organisation.'],
  ['Workforce planning', 'Match the shape of your workforce to the work ahead.'],
  ['Learning and skills', 'Build the skills your teams need next.'],
  ['Reward and benefits', 'Design pay and benefits that are fair and affordable.'],
  ['Change management', 'Bring people with you through large changes.'],
];

// Articles: [title, type, date, topics, author index, picks]. Dated before the fixture articles, so fixture lists keep
// showing the fixtures first wherever both exist (local development and CI).
const ARTICLES = [
  ['Five questions to ask before a transformation', 'Insight', '2025-02-20', ['Strategy'], 0, ['service:0']],
  ['Example Advisory Group opens a new office', 'News release', '2025-02-06', ['Strategy'], 1, []],
  ['Webinar: planning for a smaller workforce budget', 'Webinar', '2025-01-28', ['Workforce'], 5, ['workforce:2']],
  ['Case study: a faster month-end close', 'Case study', '2025-01-15', ['Strategy'], 2, ['service:2', 'industry:0']],
  ['Podcast: what boards ask about risk', 'Podcast', '2025-01-03', ['Risk'], 6, ['service:1']],
  ['Video: a day in an operations review', 'Video', '2024-12-12', ['Strategy'], 1, ['service:3']],
  ['How to read a supplier risk report', 'Insight', '2024-11-28', ['Risk'], 4, ['service:1', 'service:3']],
  ['Example Advisory Group publishes its annual review', 'News release', '2024-11-14', ['Strategy'], 0, []],
  ['Case study: one platform for three teams', 'Case study', '2024-10-30', ['Technology', 'Security'], 3, ['service:4', 'industry:5']],
  ['Newsletter: autumn edition', 'Newsletter', '2024-10-16', ['Strategy', 'Workforce', 'Content design'], 1, []],
  ['Building a skills plan that lasts', 'Insight', '2024-10-02', ['Workforce'], 5, ['workforce:3']],
  ['Webinar: choosing a data platform', 'Webinar', '2024-09-18', ['Technology', 'Performance'], 3, ['service:4']],
  ['Example Advisory Group names new board members', 'News release', '2024-09-04', ['Strategy'], 6, []],
  ['Podcast: leading through change', 'Podcast', '2024-08-21', ['Workforce'], 0, ['workforce:5']],
  ['Case study: a calmer claims season', 'Case study', '2024-08-07', ['Risk'], 2, ['industry:0', 'service:1']],
  ['What a good integration plan covers', 'Insight', '2024-07-24', ['Strategy'], 0, ['service:5']],
  ['Video: inside a planning workshop', 'Video', '2024-07-10', ['Workforce'], 5, ['workforce:2']],
  ['Energy networks and the next decade', 'Insight', '2024-06-26', ['Strategy', 'Risk'], 1, ['industry:2']],
  ['Example Advisory Group joins a sector working group', 'News release', '2024-06-12', ['Technology'], 3, []],
  ['Public services on a fixed budget', 'Insight', '2024-05-29', ['Strategy', 'Accessibility'], 4, ['industry:3']],
];

// Offices in clearly invented towns ("Example City" and the like) of a fictional country. Phone numbers are from the 555-01xx range reserved for fiction.
const TOWNS = [
  ['Example City', 'North'], ['Example Harbour', 'North'], ['Example Vale', 'North'], ['Example Heights', 'North'],
  ['Example Bay', 'North'], ['Example Park', 'North'], ['Example Ridge', 'South'], ['Example Crossing', 'South'],
  ['Example Falls', 'South'], ['Example Hollow', 'South'], ['Example Meadows', 'South'], ['Example Point', 'South'],
  ['Example Springs', 'East'], ['Example Wharf', 'East'], ['Example Grove', 'East'], ['Example Hills', 'East'],
  ['Example Fields', 'East'], ['Example Lakes', 'East'], ['Example Downs', 'West'], ['Example Gate', 'West'],
  ['Example Forest', 'West'], ['Example Quay', 'West'], ['Example Rise', 'West'], ['Example Glen', 'West'],
  ['Example Marsh', 'West'],
];

const sample = (path) => `sample/${path}`;

/** Every sample file, by path under the uSync folder. */
export function sampleFiles(schemaRoot) {
  const g = build(schemaRoot);
  const { content, gov, blockList, nested, rich, external, doc, docs, image, backgroundVideo, file, mediaItem } = g;

  // ---- Media ----
  const heroAlt = 'Abstract arcs, dots and a copper wave on dark green';
  ['home', 'enterprise', 'workforce', 'sustainability'].forEach((name, i) => mediaItem(sample(`hero-${name}.png`), `Sample hero ${name}`, heroAlt, 10 + i));
  // The three card compositions in turn (scripts/seed-images.mjs), each described as it is drawn.
  const cardAlt = [
    'Abstract rising lines in dark green and copper on sand',
    'Abstract gold disc, copper quarter circle and pale dots on dark green',
    'Abstract copper disc and teal ring over a dark green band',
  ];
  [1, 2, 3, 4, 5, 6].forEach((n) => mediaItem(sample(`card-${n}.png`), `Sample card ${n}`, cardAlt[(n - 1) % 3], 20 + n));
  PEOPLE_DATA.forEach(([name], i) => NO_PHOTO.includes(i) || mediaItem(sample(`portrait-${String(i + 1).padStart(2, '0')}.png`), `Portrait ${name}`, `Abstract geometric tile in place of a portrait of ${name}`, 30 + i));
  [1, 2, 3, 4].forEach((n) => mediaItem(sample(`award-${n}.png`), `Sample award ${n}`, `Fictional award badge ${n}`, 50 + n));
  const sizes = Object.fromEntries([...seedFiles, ...seedVideos].map((seed) => [seed.path, seed.make().length]));
  mediaItem(sample('annual-review.pdf'), 'Annual review', sizes['sample/annual-review.pdf'], 60);
  mediaItem(sample('fact-sheet.txt'), 'Fact sheet', sizes['sample/fact-sheet.txt'], 61);

  // The Sustainability page header plays it, and the post-deployment smoke test asks for it (scripts/smoke.sh).
  const video = sample(`${SAMPLE_VERSION}/background.mp4`);
  mediaItem(video, 'Background video', sizes[video], 62, 'umbracoMediaVideo');

  // ---- Keys ----
  const k = (name) => key(`content/${name}`);
  const page = (name) => ({ key: k(name), name });
  const ea = page('enterprise-advisory');
  const ws = page('workforce-solutions');
  const industries = INDUSTRIES.map(([name]) => page(`enterprise-advisory/${slug(name)}`));
  const services = SERVICES.map(([name]) => page(`enterprise-advisory/${slug(name)}`));
  const workforce = WORKFORCE.map(([name]) => page(`workforce-solutions/${slug(name)}`));
  const keys = {
    sustainability: k('sustainability'), story: k('our-story'), approach: k('our-approach'), culture: k('culture'), community: k('community'),
    leadership: k('leadership'), hub: k('news-and-resources'), listing: k('news'), offices: k('offices'), mediaCentre: k('media-centre'),
    careers: k('careers'), privacy: k('privacy'), terms: k('terms'), accessibility: k('accessibility'), cookies: k('cookies'),
  };
  const articleKeys = ARTICLES.map(([title]) => k(`news/${slug(title)}`));
  const officeKeys = TOWNS.map(([town]) => k(`offices/${slug(town)}`));
  const topicKeys = Object.fromEntries(TOPICS.map((t) => [t, k(`taxonomy/${slug(t)}`)]));
  const pick = (ref) => {
    const [kind, index] = ref.split(':');
    return { service: services, industry: industries, workforce }[kind][Number(index)].key;
  };

  // ---- Taxonomy: business topics beside the fixture topics ----
  TOPICS.forEach((topic, i) =>
    content({ file: `sample-topic-${slug(topic)}`, k: topicKeys[topic], title: topic, parent: TAXONOMY, parentName: 'Taxonomy', path: `/Home/Taxonomy/${pascal(topic)}`, level: 3, sort: 10 + i, type: 'topic', props: { description: `Articles about ${topic.toLowerCase()}.` } }));

  // ---- People: the leadership, with abstract portraits ----
  content({ file: 'sample-people', k: PEOPLE, title: 'People', parent: HOME, parentName: 'Home', path: '/Home/People', level: 2, sort: 9, type: 'peopleFolder', props: { contentOwner: GOVERNANCE.admin, reviewCycle: GOVERNANCE.cycle(24) } });
  PEOPLE_DATA.forEach(([name, job], i) => {
    const first = name.split(' ')[0];
    content({
      file: `sample-person-${String(i + 1).padStart(2, '0')}`, k: PEOPLE_KEYS[i], title: name, parent: PEOPLE, parentName: 'People', path: `/Home/People/${pascal(name)}`, level: 3, sort: i, type: 'person', template: 'Person',
      props: {
        ...gov, hideFromSearch: '', hideFromSitemap: '', metaDescription: '', title: name, jobTitle: job,
        // Half the people were reviewed recently; under the folder's 24-month cycle they stay current.
        ...(i % 2 === 0 ? { lastReviewed: GOVERNANCE.reviewed(GOVERNANCE.recently) } : {}),
        shortBio: `${first} is a synthetic person who leads part of the sample organisation.`,
        fullBio: i % 2 === 0 ? rich(`<p>${first} is a synthetic person. Every word of this biography is written for the sample site.</p><h2>Background</h2><p>${first} joined Example Advisory Group in ${2012 + i}.</p>`) : '',
        // Two people have no photo, so bio and leadership pages without one stay exercised.
        photo: NO_PHOTO.includes(i) ? '' : image(`person/${i}`, sample(`portrait-${String(i + 1).padStart(2, '0')}.png`)),
        email: i < 6 ? `${first.toLowerCase()}@example.com` : '',
        phone: i === 0 ? '+1 202 555 0150' : '',
        offices: i < 6 ? [officeKeys[i * 4]].map(udi).join(',') : '',
      },
    });
  });

  // ---- Offices ----
  content({ file: 'sample-offices', k: keys.offices, title: 'Offices', parent: HOME, parentName: 'Home', path: '/Home/Offices', level: 2, sort: 30, type: 'officeFinder', template: 'OfficeFinder', props: { ...gov, title: 'Offices', intro: 'Find an Example Advisory Group office by region, town or postal code.', metaDescription: 'Our offices across Exampleland.' } });
  TOWNS.forEach(([town, region], i) => {
    content({
      file: `sample-office-${slug(town)}`, k: officeKeys[i], title: `${town} office`, parent: keys.offices, parentName: 'Offices', path: `/Home/Offices/${pascal(town)}Office`, level: 3, sort: i, type: 'office', template: 'Office',
      props: {
        ...gov, title: `${town} office`, metaDescription: '', region: udi(REGIONS[region]),
        addressLines: `${10 + i} Example Street\nFloor ${1 + (i % 4)}`, city: town, stateProvince: `${region} Province`, postalCode: `ZZ${1 + (i % 9)} ${1 + (i % 9)}AB`, country: 'Exampleland',
        phone: `+1 202 555 01${String(10 + i).padStart(2, '0')}`, email: `${slug(town).replaceAll('-', '.')}@example.com`,
        openingHours: 'Monday to Friday, 9:00 to 17:30',
        directionsLink: json(external('Directions', `https://maps.example.com/office/${slug(town)}`, '_blank')),
      },
    });
  });

  // ---- Services and industries under two business lines ----
  const contacts = (...indexes) => indexes.map((i) => udi(PEOPLE_KEYS[i])).join(',');
  const offering = (line, parentKey, parentName, kind, list, i, related) => {
    const [name, summary] = list[i];
    const self = (kind === 'industry' ? industries : line === 'ws' ? workforce : services)[i];
    const blocks = kind === 'industry'
      ? [
        ['pageHeaderBlock', { eyebrow: 'Industry', intro: summary }],
        ['linkListBlock', { heading: 'Areas of expertise', links: docs(...related.services.slice(0, 3).map((s) => [s.title, s.key])) }],
        ['mediaTextBlock', { image: image(self.name, sample(`card-${1 + (i % 6)}.png`)), imagePosition: ['Right'], heading: `How we work with ${name.toLowerCase()} clients`, text: rich(`<p>We bring a small team who know the sector and stay until the work is done. This page is synthetic.</p>`) }],
        ['featureListBlock', { heading: 'Our solutions', layout: ['Stacked'], items: nested(
          ['featureItem', { heading: 'Diagnostic review', text: 'A short review that finds where to start.' }],
          ['featureItem', { heading: 'Improvement programme', text: 'A plan, a team and a timetable to deliver it.' }],
          ['featureItem', { heading: 'Ongoing support', text: 'Help that stays after the programme ends.' }]) }],
      ]
      : [
        ['pageHeaderBlock', { eyebrow: 'Service', intro: summary }],
        ['richTextBlock', { text: rich(`<h2>What we do</h2><p>${summary} Every word here is synthetic.</p><h2>How we work</h2><p>We start with a short diagnostic, agree a plan with you, and work alongside your teams.</p>`) }],
        ['stepsBlock', { heading: 'How an engagement runs', steps: nested(['stepItem', { title: 'Understand', text: 'We listen and look at the evidence.' }], ['stepItem', { title: 'Plan', text: 'We agree goals, scope and timing.' }], ['stepItem', { title: 'Deliver', text: 'We work alongside your teams.' }]) }],
      ];
    content({
      file: `sample-${line}-${slug(name)}`, k: self.key, title: name, parent: parentKey, parentName, path: `/Home/${pascal(parentName)}/${pascal(name)}`, level: 3, sort: i + (kind === 'service' && line === 'ea' ? 6 : 0), type: kind, template: kind === 'industry' ? 'Industry' : 'Service',
      props: {
        ...gov, hideFromSearch: '', hideFromSitemap: '', title: name, metaDescription: '', summary, listingImage: i % 2 === 0 ? image(`${self.name}/listing`, sample(`card-${1 + (i % 6)}.png`)) : '',
        blocks: blockList(self.name, blocks),
        relatedServices: related.services.map((s) => udi(s.key)).join(','), relatedIndustries: related.industries.map((s) => udi(s.key)).join(','),
        keyContacts: contacts(i % 6, (i + 1) % 6),
      },
    });
  };
  const named = (list, pages) => pages.map((p, i) => ({ title: list[i][0], key: p.key }));
  const S = named(SERVICES, services);
  const I = named(INDUSTRIES, industries);
  const W = named(WORKFORCE, workforce);
  INDUSTRIES.forEach((_, i) => offering('ea', ea.key, 'Enterprise advisory', 'industry', INDUSTRIES, i, { services: [S[i], S[(i + 1) % 6], S[(i + 3) % 6]], industries: [I[(i + 1) % 6]] }));
  SERVICES.forEach((_, i) => offering('ea', ea.key, 'Enterprise advisory', 'service', SERVICES, i, { services: [S[(i + 1) % 6]], industries: [I[i], I[(i + 2) % 6]] }));
  WORKFORCE.forEach((_, i) => offering('ws', ws.key, 'Workforce solutions', 'service', WORKFORCE, i, { services: [W[(i + 1) % 6], W[(i + 2) % 6]], industries: [] }));

  // ---- Hubs ----
  content({
    file: 'sample-enterprise-advisory', k: ea.key, title: 'Enterprise advisory', parent: HOME, parentName: 'Home', path: '/Home/EnterpriseAdvisory', level: 2, sort: 20, type: 'landing', template: 'Landing',
    props: {
      ...gov, reviewCycle: GOVERNANCE.cycle(6), title: 'Enterprise advisory', metaDescription: '', summary: 'Strategy, risk, finance, operations and technology advice for large organisations.', listingImage: image('ea/listing', sample('hero-enterprise.png')),
      showChildren: '1', childrenHeading: 'Industries and services',
      blocks: blockList('ea', [
        ['pageHeaderBlock', { eyebrow: 'Business line', intro: 'Advice for leadership teams on strategy, risk, finance, operations and technology.' }],
        ['mediaTextBlock', { image: image('ea', sample('hero-enterprise.png')), imagePosition: ['Left'], heading: 'Advice you can act on', text: rich('<p>Our advisers work in small teams with your people, so the plan is yours by the time we leave. All of this is synthetic.</p>') }],
        ['keyFiguresBlock', { heading: 'Enterprise advisory in numbers', figures: nested(['keyFigureItem', { value: '6', label: 'industries' }], ['keyFigureItem', { value: '6', label: 'services' }], ['keyFigureItem', { value: '25', label: 'offices' }]) }],
      ]),
    },
  });
  content({
    file: 'sample-workforce-solutions', k: ws.key, title: 'Workforce solutions', parent: HOME, parentName: 'Home', path: '/Home/WorkforceSolutions', level: 2, sort: 21, type: 'landing', template: 'Landing',
    props: {
      ...gov, title: 'Workforce solutions', metaDescription: '', summary: 'Hiring, leadership, skills and reward services for growing organisations.', listingImage: image('ws/listing', sample('hero-workforce.png')),
      showChildren: '1', childrenHeading: 'Our services',
      blocks: blockList('ws', [
        ['pageHeaderBlock', { eyebrow: 'Business line', intro: 'Help to find, grow and keep the people your organisation needs.' }],
        ['cardGridBlock', { heading: 'What we offer', cards: nested(
          ['cardBlock', { title: 'For growing teams', text: 'Hiring and onboarding for organisations adding people fast.', link: [doc('For growing teams', workforce[0].key)] }],
          ['cardBlock', { title: 'For new leaders', text: 'Programmes for managers stepping up.', link: [doc('For new leaders', workforce[1].key)] }],
          ['cardBlock', { title: 'For changing organisations', text: 'Support through restructures and new ways of working.', link: [doc('For changing organisations', workforce[5].key)] }]) }],
        ['ctaBlock', { heading: 'Plan your workforce for the next three years', text: 'A short workshop that sets out the skills you will need and how to get them.', link: [doc('Read about workforce planning', workforce[2].key)] }],
        ['formBlock', { heading: 'Get in touch', intro: 'Tell us what you need and we will reply within two working days. This sample keeps no messages.', list: ['general-enquiry'], consentVersion: ['2026-11'], thankYou: 'Thanks, we will be in touch.' }],
        ['contentListBlock', { heading: 'Related news', source: ['Latest articles'], topic: udi(topicKeys.Workforce), layout: ['List'], count: 4 }],
      ]),
    },
  });

  // ---- Simple pages ----
  const simple = (keyName, title, sort, blocks, parent = HOME, parentName = 'Home', level = 2, path = null, type = 'contentPage', template = 'ContentPage', extra = {}) =>
    content({ file: `sample-${slug(title)}`, k: keyName, title, parent, parentName, path: path ?? `/Home/${pascal(title)}`, level, sort, type, template, props: { ...gov, hideFromSearch: '', hideFromSitemap: '', title, metaDescription: '', blocks: blockList(slug(title), blocks), ...extra } });

  simple(keys.sustainability, 'Sustainability', 22, [
    // The sample site's one background video, so the player can be seen, and checked on a phone, wherever sample content is published.
    ['pageHeaderBlock', { eyebrow: 'Our commitments', intro: 'How Example Advisory Group reduces its own footprint and helps clients do the same.', layout: ['Title on image, start'], image: image('sustainability-header', sample('hero-sustainability.png')), backgroundVideo: backgroundVideo('sustainability-header', video) }],
    ['mediaTextBlock', { image: image('sustainability', sample('card-2.png')), imagePosition: ['Right'], heading: 'Our own footprint', text: rich('<p>We measure our travel, offices and suppliers each year and publish the results. The figures on this page are invented.</p>') }],
    ['keyFiguresBlock', { heading: 'Progress so far', figures: nested(['keyFigureItem', { value: '40%', label: 'less business travel than five years ago' }], ['keyFigureItem', { value: '100%', label: 'renewable electricity in our offices' }], ['keyFigureItem', { value: '3', label: 'annual reports published' }], ['keyFigureItem', { value: '12', label: 'community partners' }]) }],
    ['accordionBlock', { heading: 'Common questions', faqMode: 1, items: nested(['accordionItem', { summary: 'Do you publish your targets?', text: rich('<p>Yes, every year in our annual review.</p>') }], ['accordionItem', { summary: 'Do you advise on sustainability?', text: rich('<p>Yes, through both of our business lines.</p>') }]) }],
  ]);

  const about = (keyName, title, sort, intro, body, more = []) => simple(keyName, title, sort, [
    ['pageHeaderBlock', { eyebrow: 'About us', intro }],
    ['richTextBlock', { text: rich(body) }],
    ...more,
  ]);
  about(keys.story, 'Our story', 23, 'A fictional firm, founded to show how a component-based site is built.', '<h2>Where we started</h2><p>Example Advisory Group is invented. It stands in for a firm of advisers so the sample site has something to say.</p><h2>Where we are now</h2><p>Twenty-five offices across Exampleland, two business lines and a leadership team of twelve, all synthetic.</p>', [
    ['quoteBlock', { quote: 'We set out to give clear advice that people could act on the next morning.', name: 'Alex Example', role: 'Chief Executive' }],
  ]);
  about(keys.approach, 'Our approach', 24, 'Small teams, plain advice and work that lasts after we leave.', '<h2>How we work</h2><p>We agree the question first, then the evidence we need, then the answer.</p>', [
    ['stepsBlock', { heading: 'Four steps', steps: nested(['stepItem', { title: 'Listen', text: 'We start with your people.' }], ['stepItem', { title: 'Look', text: 'We gather the evidence.' }], ['stepItem', { title: 'Decide', text: 'We agree a plan together.' }], ['stepItem', { title: 'Deliver', text: 'We help you carry it out.' }]) }],
  ]);
  about(keys.culture, 'Culture', 25, 'What it is like to work at Example Advisory Group.', '<h2>Our values</h2><ul><li>Say what you mean.</li><li>Share what you know.</li><li>Finish what you start.</li></ul>');
  about(keys.community, 'Community', 26, 'How we support the towns where we work.', '<h2>Volunteering</h2><p>Everyone has two paid days a year to volunteer with a local partner. The partners are fictional.</p>', [
    ['cardGridBlock', { heading: 'Our partners', cards: nested(['cardBlock', { title: 'Example Learning Trust', text: 'Reading support for young people.' }], ['cardBlock', { title: 'Sample Food Bank', text: 'Weekly volunteering at a local food bank.' }], ['cardBlock', { title: 'Placeholder Parks', text: 'Tree planting and park clean-ups.' }]) }],
    ['contactPanelBlock', {
      heading: 'Work with us', text: 'Tell us about a local project that could use a few extra hands.',
      contactName: 'Morgan Example', contactRole: 'Chief People Officer', contactEmail: 'community@example.com', contactPhone: '+1 202 555 0104',
      link: [doc('Find an office', keys.offices)],
    }],
  ]);

  // ---- Leadership ----
  content({
    file: 'sample-leadership', k: keys.leadership, title: 'Leadership', parent: HOME, parentName: 'Home', path: '/Home/Leadership', level: 2, sort: 27, type: 'leadership', template: 'Leadership',
    props: {
      ...gov, title: 'Leadership', metaDescription: 'The people who lead Example Advisory Group.', intro: 'The executive team and the board of Example Advisory Group.',
      groups: blockList('leadership', [
        ['peopleGroup', { label: 'Executive team', people: PEOPLE_KEYS.slice(0, 6).map(udi).join(',') }],
        ['peopleGroup', { label: 'Board', people: PEOPLE_KEYS.slice(6).map(udi).join(',') }],
      ]),
    },
  });

  // ---- News: a listing that holds every article, and a hub ----
  content({ file: 'sample-news', k: keys.listing, title: 'News and insights', parent: HOME, parentName: 'Home', path: '/Home/NewsAndInsights', level: 2, sort: 28, type: 'articleListing', template: 'ArticleListing', props: { ...gov, title: 'News and insights', intro: 'Every article, news release, webinar, podcast and case study, newest first.', metaDescription: '' } });
  ARTICLES.forEach(([title, type, date, topics, author, picks], i) => {
    const servicePicks = picks.filter((p) => p.startsWith('service') || p.startsWith('workforce')).map((p) => udi(pick(p))).join(',');
    const industryPicks = picks.filter((p) => p.startsWith('industry')).map((p) => udi(pick(p))).join(',');
    content({
      file: `sample-article-${String(i + 1).padStart(2, '0')}`, k: articleKeys[i], title, parent: keys.listing, parentName: 'News and insights', path: `/Home/NewsAndInsights/${pascal(title)}`, level: 3, sort: i, type: 'article', template: 'Article',
      props: {
        ...gov, hideFromSearch: '', hideFromSitemap: '', title, articleType: json([type]), publishDate: `${date}T00:00:00`,
        // The first two articles were last reviewed long ago, so they are overdue on any day.
        ...(i < 2 ? { lastReviewed: GOVERNANCE.reviewed(GOVERNANCE.longAgo) } : {}),
        summary: `A synthetic summary of “${title}”, written for the sample site.`,
        listingImage: i % 3 === 0 ? image(`article/${i}`, sample(`card-${1 + (i % 6)}.png`)) : '',
        author: udi(PEOPLE_KEYS[author]), authorLine: '', topics: topics.map((t) => udi(topicKeys[t] ?? HAND_TOPICS[t])).join(','), services: servicePicks, industries: industryPicks,
        mediaLink: type === 'Video' || type === 'Podcast' || type === 'Webinar' ? json(external(type === 'Podcast' ? 'Listen to the episode' : type === 'Webinar' ? 'Watch the recording' : 'Watch the video', `https://media.example.org/${slug(title)}`, '_blank')) : '',
        disclaimer: i % 4 === 0 ? 'This article is general information, not advice. It is synthetic.' : '',
        blocks: blockList(`article/${i}`, [
          ['richTextBlock', { text: rich(`<p>Every word of “${title}” is synthetic, written for the sample site.</p><h2>The short version</h2><p>Start with the question, agree the evidence, then decide.</p><h2>In more detail</h2><p>Teams that agree the question first spend less time arguing about the answer.</p>`) }],
          ['calloutBlock', { tone: [i % 2 === 0 ? 'Info' : 'Note'], heading: 'Key point', text: rich('<p>Agree the question before you look for answers.</p>') }],
          ['contentListBlock', { heading: 'Related articles', source: ['Related to this page'], layout: ['Cards'], count: 3 }],
        ]),
      },
    });
  });
  simple(keys.hub, 'News and resources', 29, [
    ['pageHeaderBlock', { eyebrow: 'Insights', intro: 'Articles, news releases, webinars, podcasts, videos and case studies from Example Advisory Group.' }],
    ['cardGridBlock', { heading: 'Featured', cards: nested(...[0, 3, 4].map((i) => ['cardBlock', { title: ARTICLES[i][0], text: `${ARTICLES[i][1]} · ${ARTICLES[i][2]}`, link: [doc(ARTICLES[i][0], articleKeys[i])] }])) }],
    ['featureListBlock', { heading: 'Browse by type', layout: ['Grid'], items: nested(...[0, 1, 2, 3, 4, 5, 6, 9].map((i) => ['featureItem', { heading: ARTICLES[i][1], text: ARTICLES[i][0], link: [doc(`Read: ${ARTICLES[i][0]}`, articleKeys[i])] }])) }],
    ['linkListBlock', { heading: 'Everything', links: [doc('All news and insights', keys.listing)] }],
  ]);

  // ---- Media centre ----
  simple(keys.mediaCentre, 'Media centre', 31, [
    ['pageHeaderBlock', { eyebrow: 'Press', intro: 'Contacts, facts and resources for journalists. Everything here is synthetic.' }],
    ['contactDirectoryBlock', { heading: 'Press contacts', groups: nested(
      ['contactGroup', { heading: 'Media relations', contacts: nested(['contactCard', { name: 'Press Desk', role: 'Media relations', email: 'press@example.com', phone: '+1 202 555 0101' }], ['contactCard', { name: 'Sam Sample', role: 'Chief Operating Officer', email: 'sam@example.com' }]) }],
      ['contactGroup', { heading: 'Regional contacts', contacts: nested(['contactCard', { name: 'North press office', role: 'Regional media', email: 'north.press@example.com', phone: '+1 202 555 0102' }], ['contactCard', { name: 'South press office', role: 'Regional media', email: 'south.press@example.com', phone: '+1 202 555 0103' }]) }]) }],
    ['keyFiguresBlock', { heading: 'Facts and figures', figures: nested(['keyFigureItem', { value: '25', label: 'offices' }], ['keyFigureItem', { value: '2', label: 'business lines' }], ['keyFigureItem', { value: '18', label: 'services' }], ['keyFigureItem', { value: '6', label: 'industries' }]) }],
    ['linkListBlock', { heading: 'About the firm', links: docs(['Our story', keys.story], ['Leadership', keys.leadership], ['Offices', keys.offices]) }],
    ['contentListBlock', { heading: 'News releases', source: ['Latest articles'], articleType: ['News release'], layout: ['List'], count: 4 }],
    ['contentListBlock', { heading: 'Webinars', source: ['Latest articles'], articleType: ['Webinar'], layout: ['List'], count: 3 }],
    ['contentListBlock', { heading: 'Podcasts', source: ['Latest articles'], articleType: ['Podcast'], layout: ['List'], count: 3 }],
    ['downloadsBlock', { heading: 'Downloads', files: [file('media-centre', sample('annual-review.pdf')), file('media-centre', sample('fact-sheet.txt'))] }],
  ]);

  // ---- Careers ----
  const careersPages = ['Graduate programme', 'Experienced hires', 'Life at Example Advisory Group'].map((title) => ({ title, key: k(`careers/${slug(title)}`) }));
  content({
    file: 'sample-careers', k: keys.careers, title: 'Careers', parent: HOME, parentName: 'Home', path: '/Home/Careers', level: 2, sort: 32, type: 'landing', template: 'Landing',
    props: {
      // Careers names an owner whose account is gone, so it and its pages have no owner and the summary reports them.
      ...gov, contentOwner: GOVERNANCE.deletedUser, title: 'Careers', metaDescription: '', summary: 'Join Example Advisory Group.', listingImage: '', showChildren: '1', childrenHeading: 'Find your way in',
      blocks: blockList('careers', [
        ['pageHeaderBlock', { eyebrow: 'Careers', intro: 'Work in small teams on problems that matter to our clients. Every vacancy here is fictional.', link: external('Search jobs', 'https://careers.example.org/', '_blank') }],
        ['keyFiguresBlock', { heading: 'Working here', figures: nested(['keyFigureItem', { value: '2', label: 'volunteering days a year' }], ['keyFigureItem', { value: '25', label: 'offices to work from' }], ['keyFigureItem', { value: '30', label: 'days of leave' }]) }],
      ]),
    },
  });
  careersPages.forEach(({ title, key: ck }, i) => simple(ck, title, i, [
    ['pageHeaderBlock', { eyebrow: 'Careers', intro: `${title} at Example Advisory Group. Synthetic content.` }],
    ['richTextBlock', { text: rich('<h2>What to expect</h2><p>Training, a mentor and real client work from your first month.</p>') }],
    ['ctaBlock', { heading: 'See open roles', text: 'Our job search runs on a separate site.', link: external('Search jobs', 'https://careers.example.org/', '_blank') }],
  ], keys.careers, 'Careers', 3, `/Home/Careers/${pascal(title)}`));

  // ---- Legal ----
  [[keys.privacy, 'Privacy notice'], [keys.terms, 'Terms of use'], [keys.accessibility, 'Accessibility statement'], [keys.cookies, 'Cookies']].forEach(([lk, title], i) => simple(lk, title, 40 + i, [
    ['richTextBlock', { text: rich(`<h2>About this page</h2><p>This ${title.toLowerCase()} belongs to a fictional firm and is not a real legal document.</p><h2>Contact</h2><p>Questions about this sample go to <a href="mailto:privacy@example.com">privacy@example.com</a>.</p>`) }],
  ]));

  // ---- Home ----
  const homeBlocks = blockList('home', [
    ['heroBlock', { heading: 'Clear advice for complex organisations', intro: 'Example Advisory Group is a fictional firm. Every page of this sample site is synthetic.', image: image('home/hero', sample('hero-home.png')), link: [doc('About the firm', keys.story)] }],
    ['cardGridBlock', { heading: 'What we do', cards: nested(
      ['cardBlock', { title: 'Enterprise advisory', text: 'Strategy, risk, finance, operations and technology.', link: [doc('Enterprise advisory', ea.key)] }],
      ['cardBlock', { title: 'Workforce solutions', text: 'Hiring, leadership, skills and reward.', link: [doc('Workforce solutions', ws.key)] }],
      ['cardBlock', { title: 'Sustainability', text: 'Our commitments and how we help clients.', link: [doc('Sustainability', keys.sustainability)] }]) }],
    ['contentListBlock', { heading: 'Latest news', source: ['Latest articles'], layout: ['Cards'], count: 3 }],
    ['contentListBlock', { heading: 'More news', source: ['Picked items'], items: [3, 4, 5, 6].map((i) => udi(articleKeys[i])).join(','), layout: ['List'], count: 4 }],
    ['linkListBlock', { heading: 'All news', links: [doc('See all news and insights', keys.listing)] }],
    ['mediaTextBlock', { image: image('home/feature', sample('card-2.png')), imagePosition: ['Left'], heading: 'Twenty-five offices, one way of working', text: rich('<p>Wherever you work with us, you get the same small team and the same plain advice.</p>'), link: [doc('Find an office', keys.offices)] }],
    ['keyFiguresBlock', { heading: 'Example Advisory Group in numbers', figures: nested(['keyFigureItem', { value: '25', label: 'offices' }], ['keyFigureItem', { value: '12', label: 'leaders' }], ['keyFigureItem', { value: '18', label: 'services' }], ['keyFigureItem', { value: '6', label: 'industries' }]) }],
    ['logoStripBlock', { heading: 'Awards and recognition', logos: nested(...[1, 2, 3, 4].map((n) => ['logoItem', { image: image(`home/award/${n}`, sample(`award-${n}.png`)) }])) }],
  ]);

  // ---- Site settings: navigation and footer on the real pages ----
  const group = (heading, links) => ['navGroup', { heading, links: docs(...links) }];
  const settingsBlocks = blockList('settings/navigation', [
    ['navItem', { label: 'Enterprise advisory', link: [doc('Enterprise advisory overview', ea.key)], panelIntro: 'Advice for leadership teams on strategy, risk, finance, operations and technology.', panelLink: [doc('Get in touch', CONTACT)], groups: nested(group('Industries', I.map((p) => [p.title, p.key])), group('Services', S.map((p) => [p.title, p.key]))) }],
    ['navItem', { label: 'Workforce solutions', link: [doc('Workforce solutions overview', ws.key)], panelIntro: 'Help to find, grow and keep the people your organisation needs.', groups: nested(group('Services', W.map((p) => [p.title, p.key]))) }],
    ['navItem', { label: 'Sustainability', link: [doc('Sustainability', keys.sustainability)] }],
    ['navItem', { label: 'About', groups: nested(
      group('About us', [['Our story', keys.story], ['Our approach', keys.approach], ['Culture', keys.culture], ['Community', keys.community], ['Leadership', keys.leadership]]),
      group('News and media', [['News and resources', keys.hub], ['News and insights', keys.listing], ['Media centre', keys.mediaCentre]]),
      group('Find us', [['Offices', keys.offices], ['Contact', CONTACT]])) }],
    ['navItem', { label: 'Careers', link: [doc('Careers', keys.careers)] }],
  ]);

  return { files: g.files, homeBlocks, settingsBlocks, keys, doc, docs };
}

/**
 * Sets one property of an existing uSync content file, keeping everything else. A property the file does not hold yet
 * is added in alias order, as uSync writes them.
 */
export function withProperty(text, alias, value) {
  const pattern = new RegExp(`(    <${alias}>\\n      <Value><!\\[CDATA\\[)[\\s\\S]*?(\\]\\]></Value>\\n    </${alias}>)`);
  if (pattern.test(text)) return text.replace(pattern, (_, open, close) => `${open}${value}${close}`);
  const block = `    <${alias}>\n      <Value><![CDATA[${value}]]></Value>\n    </${alias}>\n`;
  const next = [...text.matchAll(/^    <([A-Za-z0-9]+)>\n      <Value>/gm)].find((m) => m[1] > alias);
  const at = next ? next.index : text.indexOf('  </Properties>');
  if (at < 0) throw new Error('No Properties element');
  return text.slice(0, at) + block + text.slice(at);
}

/** Every file the generator owns, with its text: the new sample files and the rewritten home and site settings. */
export function generate(root, schemaRoot) {
  const { files, homeBlocks, settingsBlocks, keys, doc, docs } = sampleFiles(schemaRoot);
  const read = (path) => readFileSync(join(root, path), 'utf8');

  let home = read('Content/home.config');
  home = withProperty(home, 'blocks', json(homeBlocks));
  home = withProperty(home, 'contentOwner', GOVERNANCE.admin);
  home = withProperty(home, 'metaDescription', 'Example Advisory Group is a fictional advisory firm. This sample site shows a component-based Umbraco build.');
  files.set('Content/home.config', home);

  let settings = read('Content/site-settings.config');
  settings = withProperty(settings, 'primaryNavigation', json(settingsBlocks));
  settings = withProperty(settings, 'utilityLinks', json(docs(['Contact', CONTACT])));
  settings = withProperty(settings, 'footerLinks', json(docs(['Our story', keys.story], ['Careers', keys.careers], ['Offices', keys.offices], ['Contact', CONTACT], ['Privacy notice', keys.privacy], ['Terms of use', keys.terms], ['Accessibility statement', keys.accessibility], ['Cookies', keys.cookies])));
  settings = withProperty(settings, 'noticeText', 'This is a sample site. Every page holds synthetic content.');
  settings = withProperty(settings, 'noticeLink', json([doc('About this sample', keys.story)]));
  settings = withProperty(settings, 'copyright', 'Example Advisory Group is a fictional firm. All content is synthetic.');
  files.set('Content/site-settings.config', settings);
  return files;
}

/** Sample files kept by hand, not generated: the taxonomy and its first topics and regions, moved from the fixtures. */
export const OWNED_BY_HAND = new Set([
  'Content/sample-taxonomy.config',
  ...['accessibility', 'content-design', 'performance', 'security'].map((t) => `Content/sample-topic-${t}.config`),
  ...['north', 'south', 'east', 'west'].map((r) => `Content/sample-region-${r}.config`),
]);

// Run directly: node scripts/sample-content.mjs, to write the files and remove sample files it no longer makes.
if (import.meta.url === `file://${process.argv[1]}`) {
  const root = HOST_USYNC;
  const files = generate(root, SCHEMA_USYNC);
  for (const folder of ['Content', 'Media']) {
    for (const name of readdirSync(join(root, folder))) {
      const path = `${folder}/${name}`;
      if (name.startsWith('sample-') && !files.has(path) && !OWNED_BY_HAND.has(path)) unlinkSync(join(root, path));
    }
  }
  for (const [path, text] of files) writeFileSync(join(root, path), text);
  console.log(`${files.size} files`);
}

