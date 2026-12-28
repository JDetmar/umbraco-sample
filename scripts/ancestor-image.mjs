// Prints the image that main published for the closest earlier commit of this checkout, pinned by digest:
// ghcr.io/<owner>/umbraco-sample@sha256:<digest>. scripts/upgrade-check.sh starts it first, to make the database that
// the image under test then upgrades (ledger DEV-031).
//
// The moving `main` tag is not used: a re-run of a main build would find its own image there, and an older pull request a
// newer one. Instead this walks the first-parent history from the parent of HEAD to the first commit with a published
// `sha-<commit>` image. In a pull request build HEAD is GitHub's merge commit, whose first parent is main. Some commits
// have no image, because a newer push cancelled their build.
//
// Prints nothing, with the reason on stderr, when there is no such image, as in a new repository before its first publish.
// Any other registry answer is an error, so a fault there never passes for "nothing to test". The package is public, so no
// sign-in is needed; a private one cannot be told from a missing one, so it also counts as no image.
// Usage: node scripts/ancestor-image.mjs [<owner>/<repository>]
import { execFileSync } from 'node:child_process';
import { pathToFileURL } from 'node:url';

/** How many commits to try. CI checks out one more than this (ci.yml, the image job's fetch-depth). */
export const COMMITS_TO_TRY = 50;

const REGISTRY = 'https://ghcr.io';
const MANIFESTS = [
  'application/vnd.oci.image.index.v1+json',
  'application/vnd.oci.image.manifest.v1+json',
  'application/vnd.docker.distribution.manifest.list.v2+json',
  'application/vnd.docker.distribution.manifest.v2+json',
].join(', ');

/** A request with a deadline (ES-043), tried three times when the network or the registry itself fails (ES-044). */
async function request(url, options, { fetch, wait }) {
  for (let attempt = 1; ; attempt += 1) {
    let failure;
    try {
      const response = await fetch(url, { ...options, signal: AbortSignal.timeout(15_000) });
      if (response.status < 500 && response.status !== 429) return response;
      failure = `answered ${response.status}`;
    } catch (error) {
      failure = `failed: ${error.cause?.message ?? error.message}`;
    }
    if (attempt === 3) throw new Error(`${url} ${failure}`);
    await wait(attempt * 2_000 + Math.random() * 1_000);
  }
}

/**
 * The image of the first commit that has one, or why there is none.
 * @param {string} repository `<owner>/<name>` in lower case
 * @param {string[]} commits full commit hashes, closest first
 * @returns {Promise<{image: string, commit: string} | {none: string}>}
 */
export async function ancestorImage(repository, commits, { fetch = globalThis.fetch, wait = (ms) => new Promise((done) => setTimeout(done, ms)) } = {}) {
  if (commits.length === 0) return { none: 'this is the first commit' };
  const network = { fetch, wait };
  const signIn = await request(`${REGISTRY}/token?service=ghcr.io&scope=repository:${repository}:pull`, {}, network);
  // The answer for a package that does not exist, and for a private one: GHCR does not say which.
  if (signIn.status === 403) return { none: `ghcr.io/${repository} does not exist or is not public` };
  if (!signIn.ok) throw new Error(`the registry's sign-in for ${repository} answered ${signIn.status}`);
  const { token } = await signIn.json();

  for (const commit of commits) {
    const url = `${REGISTRY}/v2/${repository}/manifests/sha-${commit}`;
    const manifest = await request(url, { method: 'HEAD', headers: { Authorization: `Bearer ${token}`, Accept: MANIFESTS } }, network);
    if (manifest.status === 404) continue;
    const digest = manifest.headers.get('docker-content-digest') ?? '';
    if (!manifest.ok || !/^sha256:[0-9a-f]{64}$/.test(digest)) throw new Error(`${url} answered ${manifest.status} with the digest '${digest}'`);
    return { image: `ghcr.io/${repository}@${digest}`, commit };
  }
  return { none: `none of the last ${commits.length} commits has an image in ghcr.io/${repository}` };
}

const git = (cwd, ...args) => execFileSync('git', args, { cwd, encoding: 'utf8' }).trim();

/** The commits before HEAD, closest first, following first parents; none for a repository's first commit. */
export function earlierCommits(cwd = process.cwd()) {
  const commits = git(cwd, 'rev-list', '--first-parent', `--max-count=${COMMITS_TO_TRY + 1}`, 'HEAD').split('\n').slice(1);
  // A checkout of one commit looks the same as a first commit, but there the earlier ones are only missing.
  if (commits.length === 0 && git(cwd, 'rev-parse', '--is-shallow-repository') === 'true') {
    throw new Error('this checkout has no history; fetch more than one commit');
  }
  return commits;
}

/** `<owner>/<name>` of this repository on GitHub, from CI or from the origin remote. */
export function repositoryName(cwd = process.cwd(), env = process.env) {
  const name = env.GITHUB_REPOSITORY || git(cwd, 'remote', 'get-url', 'origin').replace(/^.*github\.com[:/]/, '').replace(/\.git$/, '');
  return name.toLowerCase();
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  try {
    const found = await ancestorImage((process.argv[2] ?? repositoryName()).toLowerCase(), earlierCommits());
    if (found.image) {
      console.error(`Published before this change: ${found.image} (commit ${found.commit})`);
      console.log(found.image);
    } else {
      console.error(`No image published before this change: ${found.none}.`);
    }
  } catch (error) {
    console.error(`Could not look up the image published before this change: ${error.message}`);
    process.exitCode = 1;
  }
}
