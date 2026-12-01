import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readdirSync, readFileSync } from 'node:fs';

// npm test builds first. The module's source map feeds the end-to-end coverage report (scripts/js-coverage-report.mjs)
// and must never be served: it is written outside dist, and site.js does not point to it.
const dist = new URL('../../src/UmbracoSample.Views/wwwroot/dist/', import.meta.url);
const mapFile = new URL('../../artifacts/frontend/site.js.map', import.meta.url);

test('the served folder holds no source map, and the module names none', () => {
  assert.deepEqual(readdirSync(dist).filter((name) => name.endsWith('.map')), []);
  assert.doesNotMatch(readFileSync(new URL('site.js', dist), 'utf8'), /sourceMappingURL/);
});

test('the map outside dist describes this build of the module, with sources named from the repository root', () => {
  const map = JSON.parse(readFileSync(mapFile, 'utf8'));
  assert.equal(map.x_script_sha256, createHash('sha256').update(readFileSync(new URL('site.js', dist))).digest('hex'));
  assert.ok(map.sources.length > 0);
  assert.deepEqual(map.sources.filter((source) => !source.startsWith('frontend/src/')), []);
});
