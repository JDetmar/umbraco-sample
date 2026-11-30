// The sample site's uSync files are exactly what the generator writes, and its content stays synthetic (docs/sample-site.md).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { generate, key, OWNED_BY_HAND } from '../sample-content.mjs';

const root = join(dirname(new URL(import.meta.url).pathname), '..', '..', 'src/UmbracoSample.Web/uSync/v17');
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
    for (const phone of text.match(/\+1 202 555 \d{4}/g) ?? []) {
      assert.match(phone, /555 01\d\d$/, `${path}: ${phone} is outside the 555-01xx range reserved for fiction`);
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
