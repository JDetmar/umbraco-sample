// The sample site's uSync files are exactly what the generator writes, and its content stays synthetic (docs/sample-site.md).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { generate, key, OWNED_BY_HAND } from '../sample-content.mjs';

const root = join(dirname(new URL(import.meta.url).pathname), '..', '..', 'src/UmbracoSample.Flagship/uSync/v17');
const files = generate(root);

test('the committed sample files are exactly what the generator writes', () => {
  for (const [path, text] of files) {
    assert.equal(readFileSync(join(root, path), 'utf8'), text, `${path} differs: run node scripts/sample-content.mjs`);
  }
});

test('every sample file is the generator\'s or kept by hand, so none is left over', () => {
  for (const folder of ['Content', 'Media']) {
    for (const name of readdirSync(join(root, folder)).filter((n) => n.startsWith('sample-'))) {
      const path = `${folder}/${name}`;
      assert.ok(files.has(path) || OWNED_BY_HAND.has(path), `${path} is neither generated nor kept by hand`);
    }
  }
});

test('keys are stable and every generated key is unique', () => {
  assert.equal(key('a'), key('a'));
  assert.notEqual(key('a'), key('b'));
  const keys = [...files.values()].map((text) => text.match(/<(?:Content|Media) Key="([^"]+)"/)?.[1]).filter(Boolean);
  assert.equal(new Set(keys).size, keys.length);
});

test('sample content uses only fictional contact details', () => {
  for (const [path, text] of files) {
    for (const email of text.match(/[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]+/g) ?? []) {
      assert.match(email, /@example\.(com|org)$/, `${path}: ${email}`);
    }
    // Anything that looks like a phone number must be a 555-01xx number, the range reserved for fiction.
    for (const phone of text.match(/\+\d{1,3} \(?\d{1,4}\)? ?\d{3,4} \d{3,4}(?: \d{3,4})?|(?<![-\w])\d{3}-\d{4}(?![-\w])/g) ?? []) {
      assert.match(phone, /555[ -]01\d\d$/, `${path}: ${phone} is outside the 555-01xx range reserved for fiction`);
    }
    for (const url of text.match(/https?:\/\/[^\s"<]+/g) ?? []) {
      // The one real address: the footer's link to this repository's own source.
      if (url === 'https://github.com/JDetmar/umbraco-sample') continue;
      assert.match(new URL(url).hostname, /(^|\.)example\.(com|org)$/, `${path}: ${url}`);
    }
  }
});

test('no sample page is a fixture, so every one ships and imports on dev', () => {
  for (const [path, text] of files) {
    assert.ok(!path.includes('fixture-'), path);
    assert.doesNotMatch(text, /<hideFromSitemap>\s*<Value><!\[CDATA\[1\]\]>/, `${path} is hidden from the sitemap`);
  }
});

test('every page the sample content links or picks is sample content, never a fixture', () => {
  const contentDir = join(root, 'Content');
  const byKey = new Map(readdirSync(contentDir).map((name) => [readFileSync(join(contentDir, name), 'utf8').match(/<Content Key="([^"]+)"/)?.[1]?.replaceAll('-', ''), name]));
  const mediaDir = join(root, 'Media');
  const mediaKeys = new Map(readdirSync(mediaDir).map((name) => [readFileSync(join(mediaDir, name), 'utf8').match(/<Media Key="([^"]+)"/)?.[1], name]));
  const shipped = [...files.keys(), 'Content/contact.config', 'Content/search.config', 'Content/page-not-found.config', ...OWNED_BY_HAND];
  for (const path of shipped.filter((p) => p.startsWith('Content/'))) {
    const text = readFileSync(join(root, path), 'utf8');
    for (const [, k] of text.matchAll(/umb:\/\/document\/([0-9a-f]{32})/g)) {
      assert.ok(byKey.has(k), `${path} names a missing page ${k}`);
      assert.ok(!byKey.get(k).startsWith('fixture-'), `${path} names the fixture ${byKey.get(k)}`);
    }
    for (const [, k] of text.matchAll(/"mediaKey": "([^"]+)"/g)) {
      assert.ok(mediaKeys.has(k), `${path} names missing media ${k}`);
      assert.ok(!mediaKeys.get(k).startsWith('fixture-'), `${path} names the fixture media ${mediaKeys.get(k)}`);
    }
  }
});
