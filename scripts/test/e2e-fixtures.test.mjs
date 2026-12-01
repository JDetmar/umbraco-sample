import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';

// A spec that imports test from @playwright/test directly would run without the coverage fixture, and the site
// module's coverage report would quietly leave its tests out (e2e/tests/fixtures.mjs).
test('every end-to-end spec takes test and expect from the coverage fixture', () => {
  const directory = new URL('../../e2e/tests/', import.meta.url);
  const specs = readdirSync(directory).filter((name) => name.endsWith('.spec.mjs'));
  assert.ok(specs.length > 0);
  const direct = specs.filter((name) => /from\s*['"]@playwright\/test['"]/.test(readFileSync(new URL(name, directory), 'utf8')));
  assert.deepEqual(direct, []);
});
