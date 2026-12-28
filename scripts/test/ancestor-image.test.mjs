// Which image the upgrade check starts from (scripts/ancestor-image.mjs), against a stand-in for the registry and a
// throwaway Git repository.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { ancestorImage, COMMITS_TO_TRY, earlierCommits, repositoryName } from '../ancestor-image.mjs';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const digest = `sha256:${'a'.repeat(64)}`;
const noWait = { wait: async () => {} };

/** A registry with an image for each commit in <code>published</code>; it records the commits it was asked for. */
function registry(published, { signIn = 200, manifest } = {}) {
  const asked = [];
  const fetch = async (url) => {
    if (url.includes('/token?')) return new Response(JSON.stringify({ token: 't' }), { status: signIn });
    const commit = url.split('/manifests/sha-')[1];
    asked.push(commit);
    if (manifest) return manifest(asked.length);
    return published.includes(commit) ? new Response(null, { status: 200, headers: { 'docker-content-digest': digest } }) : new Response(null, { status: 404 });
  };
  return { fetch, asked, ...noWait };
}

test('the closest commit with an image wins, past commits whose build was cancelled', async () => {
  const site = registry(['c3', 'c4']);
  assert.deepEqual(await ancestorImage('owner/site', ['c1', 'c2', 'c3', 'c4'], site), { image: `ghcr.io/owner/site@${digest}`, commit: 'c3' });
  assert.deepEqual(site.asked, ['c1', 'c2', 'c3']);
});

test('no image for any commit is an answer, not an error', async () => {
  assert.match((await ancestorImage('owner/site', ['c1', 'c2'], registry([]))).none, /none of the last 2 commits/);
});

test('a package that does not exist yet is an answer, not an error', async () => {
  assert.match((await ancestorImage('owner/new', ['c1'], registry([], { signIn: 403 }))).none, /does not exist or is not public/);
});

const faults = [
  ['a sign-in the registry refuses for another reason', { signIn: 401 }, /sign-in for owner\/site answered 401/],
  ['a manifest request it refuses', { manifest: () => new Response(null, { status: 403 }) }, /answered 403/],
  ['an image with no digest', { manifest: () => new Response(null, { status: 200 }) }, /with the digest ''/],
  ['a registry that stays down', { manifest: () => new Response(null, { status: 503 }) }, /answered 503/],
  ['a network that stays down', { manifest: () => { throw new TypeError('fetch failed'); } }, /fetch failed/],
];
for (const [name, options, message] of faults) {
  test(`${name} is an error, never "nothing to test"`, async () => {
    await assert.rejects(ancestorImage('owner/site', ['c1'], registry([], options)), message);
  });
}

test('a registry that recovers is asked again', async () => {
  const manifest = (attempt) => (attempt < 3 ? new Response(null, { status: 502 }) : new Response(null, { status: 200, headers: { 'docker-content-digest': digest } }));
  assert.equal((await ancestorImage('owner/site', ['c1'], registry([], { manifest }))).commit, 'c1');
});

test('the waits between attempts grow and are jittered', async () => {
  const waits = [];
  const down = registry([], { manifest: () => new Response(null, { status: 503 }) });
  await assert.rejects(ancestorImage('owner/site', ['c1'], { ...down, wait: async (ms) => { waits.push(ms); } }));
  assert.equal(waits.length, 2);
  assert.ok(waits[0] >= 2_000 && waits[0] < 3_000 && waits[1] >= 4_000 && waits[1] < 5_000, `waited ${waits}`);
  assert.ok(waits.some((ms) => ms % 1_000 !== 0), `no jitter in ${waits}`);
});

test("a repository's first commit has nothing to upgrade from, but a checkout without history is an error", async () => {
  const folder = mkdtempSync(join(tmpdir(), 'ancestor-image-'));
  try {
    const git = (cwd, ...args) => execFileSync('git', ['-c', 'user.name=t', '-c', 'user.email=t@example.com', '-c', 'commit.gpgsign=false', ...args], { cwd, stdio: 'ignore' });
    const source = join(folder, 'source');
    git(folder, 'init', '-b', 'main', source);
    git(source, 'commit', '--allow-empty', '-m', 'first');
    assert.deepEqual(earlierCommits(source), []);
    assert.match((await ancestorImage('owner/new', [], registry([]))).none, /first commit/);

    git(source, 'commit', '--allow-empty', '-m', 'second');
    git(folder, 'clone', '--depth', '1', `file://${source}`, 'shallow');
    assert.throws(() => earlierCommits(join(folder, 'shallow')), /no history/);
  } finally {
    rmSync(folder, { recursive: true, force: true });
  }
});

test('in a merge commit, as CI checks out a pull request, the search starts at main and leaves out the branch', () => {
  const folder = mkdtempSync(join(tmpdir(), 'ancestor-image-'));
  try {
    const git = (...args) => execFileSync('git', ['-c', 'user.name=t', '-c', 'user.email=t@example.com', '-c', 'commit.gpgsign=false', ...args], { cwd: folder, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim();
    const commit = (message) => { git('commit', '--allow-empty', '-m', message); return git('rev-parse', 'HEAD'); };
    git('init', '-b', 'main');
    const first = commit('first');
    git('checkout', '-b', 'branch');
    commit('on the branch');
    git('checkout', 'main');
    const second = commit('second');
    git('merge', '--no-ff', '-m', 'merge', 'branch');
    assert.deepEqual(earlierCommits(folder), [second, first]);
    git('remote', 'add', 'origin', 'git@github.com:Owner/Site.git');
    assert.equal(repositoryName(folder, {}), 'owner/site');
    assert.equal(repositoryName(folder, { GITHUB_REPOSITORY: 'Other/Name' }), 'other/name');
  } finally {
    rmSync(folder, { recursive: true, force: true });
  }
});

test('CI checks out as many commits as the search tries, and the commit under test', () => {
  const ci = readFileSync(join(root, '.github', 'workflows', 'ci.yml'), 'utf8');
  const job = ci.slice(ci.indexOf('\n  image-host:'), ci.indexOf('\n  image:'));
  assert.equal(job.match(/fetch-depth: (\d+)/)?.[1], String(COMMITS_TO_TRY + 1));
});
