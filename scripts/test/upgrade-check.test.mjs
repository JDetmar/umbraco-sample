// The upgrade check (scripts/upgrade-check.sh) with stand-ins for the container runtime and curl, so each case shows one
// outcome deciding the result. The real thing runs in CI's image job.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFile } from 'node:child_process';
import { chmodSync, existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { delimiter, dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { promisify } from 'node:util';

const script = join(dirname(fileURLToPath(import.meta.url)), '..', 'upgrade-check.sh');

// Keeps its state in files: which image runs, and what it was called with. A site's import status and health come from
// the case's variables, by image (EARLIER_* and TESTED_*).
const runtime = `#!/usr/bin/env bash
echo "$*" >> "$STATE/calls"
case "$1" in
  run) for last in "$@"; do :; done; case "$*" in *mssql*|*sql-image*) ;; *) echo "$last" > "$STATE/site";; esac ;;
  image) case "$*" in *missing*) exit 1 ;; esac ;;
  port) if [ "$(cat "$STATE/site")" = tested ] && [ -n "$TESTED_STOPS" ]; then exit 1; fi; echo 127.0.0.1:5000 ;;
  inspect) if [ "$(cat "$STATE/site")" = tested ] && [ -n "$TESTED_STOPS" ]; then echo false; else echo true; fi ;;
  exec) case "$*" in *StartupImport*) case "$(cat "$STATE/site" 2> /dev/null)" in earlier) echo "$EARLIER_IMPORT" ;; tested) echo "$TESTED_IMPORT" ;; esac ;; esac ;;
  logs) echo '{"@m":"Health check schema: 1 schema item(s) differ from the uSync files in this build: ContentTypeHandler:pageHeaderBlock."}' ;;
esac
`;
const curl = `#!/usr/bin/env bash
case "$*" in
  */health/ready*) printf Healthy ;;
  */health/schema*) if [ "$(cat "$STATE/site")" = earlier ]; then printf '%s' "$EARLIER_SCHEMA"; else printf '%s' "$TESTED_SCHEMA"; fi ;;
esac
`;

const imported = (start, errors = 0) => `{"State":"Completed","StartedUtc":"${start}","ItemsProcessed":9,"Changes":1,"Errors":${errors}}`;
const good = { EARLIER_IMPORT: imported('one'), EARLIER_SCHEMA: 'Healthy', TESTED_IMPORT: imported('two'), TESTED_SCHEMA: 'Healthy', TESTED_STOPS: '' };

async function upgrade(changes = {}, { args = ['tested', 'earlier'], tools = [] } = {}) {
  const state = mkdtempSync(join(tmpdir(), 'upgrade-check-'));
  try {
    for (const [name, text] of [['runtime', runtime], ['curl', curl], ['sleep', '#!/bin/sh\nexec /bin/sleep 0.05\n'], ...tools]) {
      writeFileSync(join(state, name), text);
      chmodSync(join(state, name), 0o755);
    }
    const env = { ...process.env, ...good, ...changes, STATE: state, PATH: `${state}${delimiter}${process.env.PATH}`, CONTAINER_RUNTIME: 'runtime', SQL_IMAGE: 'sql-image', UPGRADE_START_SECONDS: '2', GITHUB_ACTIONS: '' };
    const result = await promisify(execFile)('bash', [script, ...args], { env }).then(
      ({ stdout, stderr }) => ({ code: 0, stdout, stderr }),
      (error) => ({ code: error.code, stdout: error.stdout, stderr: error.stderr }),
    );
    return { ...result, calls: existsSync(join(state, 'calls')) ? readFileSync(join(state, 'calls'), 'utf8') : '' };
  } finally {
    rmSync(state, { recursive: true, force: true });
  }
}

test('an image whose schema matches after its first start passes, and everything it started is removed', async () => {
  const { code, stdout, stderr, calls } = await upgrade();
  assert.equal(code, 0, stderr);
  assert.match(stdout, /ok {3}the schema matches/);
  const lines = calls.trim().split('\n');
  const sites = lines.filter((line) => line.startsWith('run ') && !line.endsWith('sql-image'));
  assert.equal(sites.length, 2);
  for (const site of sites) {
    assert.match(site, /UpgradeUnattended=true/, 'the site upgrades its own database, as a deployed one does');
    assert.match(site, /ImportAtStartup=All/);
  }
  assert.ok(lines.findIndex((line) => line.startsWith('stop ')) < lines.indexOf(sites[1]), 'the earlier site stops before the next starts');
  assert.match(lines.at(-2), /^rm --force --volumes \S+-earlier \S+-tested \S+-sql$/);
  assert.match(lines.at(-1), /^network rm /);
});

const failures = [
  ['a schema that differs after the first start', { TESTED_SCHEMA: 'Unhealthy' }, /is 'Unhealthy' after the first start .*ContentTypeHandler:pageHeaderBlock\.\n[\s\S]*put it last on its tab/],
  ['no answer from the schema check', { TESTED_SCHEMA: '' }, /is 'no answer'/],
  ['an import with errors, though the schema matches', { TESTED_IMPORT: imported('two', 1) }, /tested imported with errors/],
  ['an import that never runs, though the site is ready', { TESTED_IMPORT: good.EARLIER_IMPORT }, /tested was not ready with its import finished within 2s/],
  ['an import that never finishes', { TESTED_IMPORT: '{"State":"Running","StartedUtc":"two"}' }, /tested was not ready with its import finished/],
  ['a site that stops while starting', { TESTED_STOPS: 'yes' }, /tested stopped while it was starting/],
  ['an earlier image that does not match its own schema', { EARLIER_SCHEMA: 'Unhealthy' }, /nothing sound to upgrade/],
];
for (const [name, changes, message] of failures) {
  test(`${name} fails, and everything it started is removed`, async () => {
    const { code, stderr, calls } = await upgrade(changes);
    assert.equal(code, 1, stderr);
    assert.match(stderr, message);
    assert.match(calls.trim().split('\n').at(-1), /^network rm /);
  });
}

// Without an earlier image as an argument, scripts/ancestor-image.mjs finds it; a stand-in for node gives its answer.
const lookup = (body) => ({ args: ['tested'], tools: [['node', `#!/bin/sh\n${body}\n`]] });

test('the image published before this change is the default start', async () => {
  const { code, stderr, calls } = await upgrade({}, lookup('echo earlier'));
  assert.equal(code, 0, stderr);
  assert.match(calls, /^run .* earlier$/m);
});

test('where nothing was published yet, the check is skipped and says so', async () => {
  const { code, stdout, stderr, calls } = await upgrade({}, lookup('exit 0'));
  assert.equal(code, 0);
  assert.match(stderr, /Upgrade check skipped: found no public image from before this change/);
  assert.doesNotMatch(stdout, /ok/);
  assert.doesNotMatch(calls, /^run /m);
});

test('a failed look-up fails the check instead of skipping it', async () => {
  const { code, calls } = await upgrade({}, lookup('exit 1'));
  assert.notEqual(code, 0);
  assert.doesNotMatch(calls, /^run /m);
});

test('an image under test that was never built is named before anything starts', async () => {
  const { code, stderr, calls } = await upgrade({}, { args: ['missing', 'earlier'] });
  assert.equal(code, 2);
  assert.match(stderr, /no local image missing\. Build it with make image/);
  assert.doesNotMatch(calls, /^run /m);
});
