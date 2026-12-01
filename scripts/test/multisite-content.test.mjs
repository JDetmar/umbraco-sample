// The multi-site host's uSync files are exactly what the generator writes, each site's content stays within its own
// root, and the host's configuration names the same keys (docs/multi-site.md).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { generate, siteKeys, SITES, MULTISITE_USYNC } from '../multisite-content.mjs';
import { SCHEMA_USYNC } from '../sample-content.mjs';

const files = generate(SCHEMA_USYNC);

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

test('every key is unique', () => {
  const keys = [...files.values()].map((text) => text.match(/<(?:Content|Media) Key="([^"]+)"/)[1]);
  assert.equal(new Set(keys).size, keys.length);
});

test('each site\'s pages sit under its own root, and its marker word appears in no other site', () => {
  for (const site of SITES) {
    const { root } = siteKeys(site.name);
    const own = [...files].filter(([path]) => path.startsWith(`Content/${site.name}-`));
    for (const [path, text] of own) {
      const level = Number(text.match(/Level="(\d+)"/)[1]);
      if (level === 1) assert.match(text, new RegExp(`Key="${root}"`), `${path} is the root`);
      else assert.ok(text.includes(`<Path>/${site.title.replace(/[^A-Za-z0-9]+/g, '')}/`), `${path} is under ${site.title}`);
    }
    for (const [path, text] of files) {
      if (!path.includes(`/${site.name}-`)) assert.ok(!text.includes(site.marker), `${path} mentions ${site.marker}, ${site.name}'s word`);
    }
  }
});

test('the host\'s configuration names each site\'s root, media folder and page-not-found page', () => {
  const settings = JSON.parse(readFileSync(join(MULTISITE_USYNC, '..', '..', 'appsettings.json'), 'utf8'));
  for (const site of SITES) {
    const { root, media, notFound } = siteKeys(site.name);
    assert.deepEqual(settings.Site.Roots[site.name], { Content: root, Media: media, NotFound: notFound });
  }
  assert.deepEqual(Object.keys(settings.Site.Roots).sort(), SITES.map((s) => s.name).sort());
});

test('multi-site content uses only fictional contact details and link hosts', () => {
  for (const [path, text] of files) {
    for (const email of text.match(/[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]+/g) ?? []) {
      assert.match(email, /@example\.(com|org)$/, `${path}: ${email}`);
    }
    for (const url of text.match(/https?:\/\/[^"\s\\]+/g) ?? []) {
      assert.match(url, /^https?:\/\/([a-z0-9-]+\.)*example\.(com|org)(\/|$)/, `${path}: ${url}`);
    }
  }
});
