// The multi-site host's uSync files are exactly what the generator writes from the site modules in scripts/sites, each
// site's content stays within its own root, and the host's configuration names the same keys (docs/multi-site.md). The
// rules run for every module found, and again for a third site generated from a temporary folder of modules.
import { test, before, after } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync, mkdtempSync, rmSync, copyFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { tmpdir } from 'node:os';
import { generate, loadSites, siteKeys, MULTISITE_USYNC, SITES_FOLDER } from '../multisite-content.mjs';
import { SCHEMA_USYNC } from '../sample-content.mjs';

const files = await generate(SCHEMA_USYNC);
const sites = await loadSites();

/** The rules every site's generated files meet: unique keys, its own root, its marker word, fictional contacts. */
function siteRules(files, sites) {
  const keys = [...files.values()].map((text) => text.match(/<(?:Content|Media) Key="([^"]+)"/)[1]);
  assert.equal(new Set(keys).size, keys.length, 'every key is unique');

  for (const site of sites) {
    const { root } = siteKeys(site.name);
    const own = [...files].filter(([path]) => path.startsWith(`Content/${site.name}-`));
    assert.ok(own.length > 0, `${site.name} has content`);
    for (const [path, text] of own) {
      const level = Number(text.match(/Level="(\d+)"/)[1]);
      if (level === 1) assert.match(text, new RegExp(`Key="${root}"`), `${path} is the root`);
      else assert.ok(text.includes(`<Path>/${site.title.replace(/[^A-Za-z0-9]+/g, '')}/`), `${path} is under ${site.title}`);
    }
    for (const [path, text] of files) {
      if (!path.includes(`/${site.name}-`)) assert.ok(!text.includes(site.marker), `${path} mentions ${site.marker}, ${site.name}'s word`);
    }
  }

  for (const [path, text] of files) {
    for (const email of text.match(/[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]+/g) ?? []) {
      assert.match(email, /@example\.(com|org)$/, `${path}: ${email}`);
    }
    for (const url of text.match(/https?:\/\/[^"\s\\]+/g) ?? []) {
      assert.match(url, /^https?:\/\/([a-z0-9-]+\.)*example\.(com|org)(\/|$)/, `${path}: ${url}`);
    }
  }
}

test('the committed multi-site files are exactly what the generator writes, and no other file is left over', () => {
  for (const [path, text] of files) {
    assert.equal(readFileSync(join(MULTISITE_USYNC, path), 'utf8'), text, `${path} differs: run node scripts/multisite-content.mjs`);
  }
  for (const folder of ['Content', 'Media']) {
    for (const name of readdirSync(join(MULTISITE_USYNC, folder))) {
      assert.ok(files.has(`${folder}/${name}`), `${folder}/${name} is not the generator's`);
    }
  }
});

test("no hostname is committed: the host's uSync folder holds only content, media and its settings file", () => {
  // Hostnames come from configuration and are bound at startup (ADR 0024); uSync's domain handler is off for this host.
  assert.deepEqual(readdirSync(MULTISITE_USYNC).sort(), ['Content', 'Media', 'usync.config']);
  const settings = JSON.parse(readFileSync(join(MULTISITE_USYNC, '..', '..', 'appsettings.json'), 'utf8'));
  assert.deepEqual(settings.uSync.Sets.Default.DisabledHandlers, ['DomainHandler']);
});

test('every module in scripts/sites is a site, named by its file, in sort order', () => {
  const names = readdirSync(SITES_FOLDER).filter((f) => f.endsWith('.mjs')).map((f) => f.slice(0, -'.mjs'.length));
  assert.deepEqual(sites.map((s) => s.name).sort(), names.sort());
  assert.ok(sites.length > 0, 'there are site modules');
  for (let i = 1; i < sites.length; i++) assert.ok(sites[i - 1].sort < sites[i].sort, `${sites[i - 1].name} sorts before ${sites[i].name}`);
});

test('every site module\'s files meet the rules: unique keys, own root, marker word, fictional contact details', () => {
  siteRules(files, sites);
});

test('the host\'s configuration names each site\'s root, media folder and page-not-found page', () => {
  const settings = JSON.parse(readFileSync(join(MULTISITE_USYNC, '..', '..', 'appsettings.json'), 'utf8'));
  for (const site of sites) {
    const { root, media, notFound } = siteKeys(site.name);
    assert.deepEqual(settings.Site.Roots[site.name], { Content: root, Media: media, NotFound: notFound });
  }
  assert.deepEqual(Object.keys(settings.Site.Roots).sort(), sites.map((s) => s.name).sort());
});

// A third site from a temporary folder of modules, with an image from a temporary seed-media root.
const SITE_C = `export const site = {
  sort: 2,
  title: 'Demo Rowing Club',
  intro: 'A fictional rowing club. Every page of this site is synthetic.',
  marker: 'oarlock',
};
export const write = (b) => {
  b.content({
    file: 'site-c-home', k: b.keys.root, title: site.title, parent: '00000000-0000-0000-0000-000000000000', parentName: '',
    path: '/DemoRowingClub', level: 1, sort: b.sort, type: 'home', template: 'Home',
    props: { contentOwner: b.GOVERNANCE.admin, title: site.title, metaDescription: site.intro },
  });
  b.content({
    file: 'site-c-about', k: b.k('about'), title: 'About us', parent: b.keys.root, parentName: site.title,
    path: '/DemoRowingClub/AboutUs', level: 2, sort: 0, type: 'contentPage', template: 'ContentPage',
    props: { ...b.gov, title: 'About us', metaDescription: 'Only this site mentions an oarlock.' },
  });
  b.mediaFolder();
  b.imageItem({ path: 'site-c/boat.png', name: 'Boat on a river', alt: 'Abstract shapes', sort: 0 });
};
`;

/** A PNG header with width 640 and height 360, written into the bytes as literals: 33 bytes in all. */
const png = () => {
  const bytes = Buffer.alloc(33);
  Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]).copy(bytes, 0);
  bytes.writeUInt32BE(13, 8);
  bytes.write('IHDR', 12, 'latin1');
  bytes.writeUInt32BE(640, 16);
  bytes.writeUInt32BE(360, 20);
  return bytes;
};

let temp;
before(() => {
  temp = mkdtempSync(join(tmpdir(), 'multisite-'));
});
after(() => {
  rmSync(temp, { recursive: true, force: true });
});

test('a site, page or media name with XML characters is escaped wherever it is written', async () => {
  const folder = join(temp, 'named-sites');
  const media = join(temp, 'named-media');
  mkdirSync(folder);
  mkdirSync(join(media, 'site-c'), { recursive: true });
  writeFileSync(join(media, 'site-c', 'boat.png'), png());
  writeFileSync(join(folder, 'site-c.mjs'), SITE_C
    .replace("'Demo Rowing Club'", "'Rowing & \"Sailing\" Club'")
    .replace("title: 'About us', parent", "title: 'Boats < 5 m', parent")
    .replace("'Boat on a river'", "'Oars > sails & rudders'"));

  const files = await generate(SCHEMA_USYNC, { sites: folder, seedMedia: media });

  const site = 'Rowing &amp; &quot;Sailing&quot; Club';
  const names = [
    ['Content/site-c-home.config', site, ''],
    ['Content/site-c-about.config', 'Boats &lt; 5 m', site],
    ['Media/site-c-media.config', site, ''],
    ['Media/site-c-oars-sails-rudders.config', 'Oars &gt; sails &amp; rudders', site],
  ];
  assert.equal(files.size, names.length);
  for (const [path, name, parent] of names) {
    const text = files.get(path);
    assert.ok(text.includes(` Alias="${name}" Level=`), `${path}: Alias`);
    assert.ok(text.includes(`<NodeName Default="${name}" />`), `${path}: NodeName`);
    assert.ok(text.includes(`">${parent}</Parent>`), `${path}: Parent`);
    assert.doesNotMatch(text.replace(/<!\[CDATA\[[\s\S]*?\]\]>/g, ''), /&(?!amp;|lt;|gt;|quot;)/, `${path}: a bare & outside CDATA`);
  }
});

test('a third site in a folder of modules is generated with no edit to the generator', async () => {
  const folder = join(temp, 'sites');
  const media = join(temp, 'media');
  mkdirSync(folder);
  mkdirSync(join(media, 'site-c'), { recursive: true });
  copyFileSync(join(SITES_FOLDER, 'site-a.mjs'), join(folder, 'site-a.mjs'));
  copyFileSync(join(SITES_FOLDER, 'site-b.mjs'), join(folder, 'site-b.mjs'));
  const two = await generate(SCHEMA_USYNC, { sites: folder, seedMedia: media });
  writeFileSync(join(folder, 'site-c.mjs'), SITE_C);
  writeFileSync(join(media, 'site-c', 'boat.png'), png());

  const three = await generate(SCHEMA_USYNC, { sites: folder, seedMedia: media });

  for (const path of ['Content/site-c-home.config', 'Content/site-c-about.config', 'Media/site-c-media.config', 'Media/site-c-boat-on-a-river.config']) {
    assert.ok(three.has(path), `${path} is generated`);
  }
  const item = three.get('Media/site-c-boat-on-a-river.config');
  const value = (alias) => new RegExp(`<${alias}>\\s*<Value><!\\[CDATA\\[([\\s\\S]*?)\\]\\]></Value>`).exec(item)?.[1];
  assert.match(item, /<ContentType>Image<\/ContentType>/);
  assert.equal(value('umbracoWidth'), '640');
  assert.equal(value('umbracoHeight'), '360');
  assert.equal(value('umbracoBytes'), '33');
  assert.equal(value('umbracoExtension'), 'png');
  assert.equal(value('altText'), 'Abstract shapes');
  assert.deepEqual(JSON.parse(value('umbracoFile')), { src: '/media/site-c/boat.png', crops: [] });
  assert.equal(/<Parent Key="([^"]+)">/.exec(item)[1], siteKeys('site-c').media);
  assert.match(three.get('Media/site-c-media.config'), /<SortOrder>2<\/SortOrder>/);

  for (const [path, text] of two) assert.equal(three.get(path), text, `${path} is the same as without site-c`);
  assert.equal(three.size, two.size + 4);

  siteRules(three, await loadSites(folder));
});

test('two site modules with the same sort stop the generator, naming both files', async () => {
  const folder = join(temp, 'same-sort');
  mkdirSync(folder);
  copyFileSync(join(SITES_FOLDER, 'site-a.mjs'), join(folder, 'site-a.mjs'));
  writeFileSync(join(folder, 'site-z.mjs'), "export const site = { sort: 0, title: 'Z', marker: 'zebra' };\nexport const write = () => {};\n");
  await assert.rejects(loadSites(folder), (error) => {
    assert.match(error.message, /site-a\.mjs/);
    assert.match(error.message, /site-z\.mjs/);
    return true;
  });
});

test('a site module without a write function stops the generator, naming the file', async () => {
  const folder = join(temp, 'no-write');
  mkdirSync(folder);
  writeFileSync(join(folder, 'site-q.mjs'), "export const site = { sort: 0, title: 'Q', marker: 'quince' };\n");
  await assert.rejects(loadSites(folder), /site-q\.mjs: exports no write function/);
});
