// Finds the stack this checkout runs (make run, or make run ISOLATED=1 beside another checkout's stack), so the e2e,
// Lighthouse and smoke targets test it and never another checkout's. It asks the Aspire CLI to describe the AppHost at
// this checkout's own path: the CLI answers only for an AppHost started from that path, and says nothing when none is
// running, so there is no default to fall back to. In isolated mode the ports change on every start, which is why they
// are read here rather than written anywhere.
// A stack that is still starting is waited for, for up to five minutes. No stack at all, or a site that cannot start,
// fails at once. Only the target goes to standard output, because the callers read it; the wait is reported on standard
// error.
// Usage: node scripts/local-stack.mjs [--no-wait]    prints "<flagship base URL> <multi-site host port>" on one line
import { execFileSync } from 'node:child_process';
import { dirname, join } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import { fileURLToPath } from 'node:url';

/** The AppHost project of the checkout that holds this script. */
export const appHostPath = (root) => join(root, 'src', 'UmbracoSample.AppHost', 'UmbracoSample.AppHost.csproj');

/** The Aspire CLI call that describes this checkout's stack: the pinned local tool, asked about this AppHost only. */
export const describeCommand = (root) => [
  'dotnet',
  ['aspire', 'describe', '--apphost', appHostPath(root), '--format', 'Json', '--non-interactive', '--nologo'],
];

/** The Aspire states a resource does not leave by itself, so waiting would only hide the failure. */
const finalStates = new Set(['FailedToStart', 'Exited', 'Finished', 'RuntimeUnhealthy', 'Stopping']);

/**
 * What the sites wait for (AppHost.cs). When one of these fails, a site stays Waiting, so its own state never says so.
 * Named rather than every resource, because the AppHost's build step is meant to finish.
 */
const siteDependencies = ['sql', 'map-stub'];

/** The stack runs, but a site has no URL yet: the one failure that waiting can cure. */
class StackStartingError extends Error {
  constructor(message, status) {
    super(message);
    this.status = status;
  }
}

/** Fails when one of the named resources is in a final state, whether or not it still lists a URL. */
function refuseFinalState(resources, names) {
  for (const { displayName, state } of resources) {
    if (names.includes(displayName) && finalStates.has(state)) {
      throw new Error(`'${displayName}' is not running (state: ${state}); the Aspire dashboard shows its log.`);
    }
  }
}

/**
 * The plain http URL of a site resource: the endpoint's own URL on localhost, not one of the *.localhost hostnames
 * the AppHost lists beside it (AppHost.cs, BindLocalSites).
 */
function siteUrl(resources, name) {
  const resource = resources.find((candidate) => candidate.displayName === name);
  if (!resource) throw new StackStartingError(`The running stack has no '${name}' resource.`, `'${name}' is not listed yet`);
  const url = (resource.urls ?? [])
    .map((entry) => new URL(entry.url))
    .find((candidate) => candidate.protocol === 'http:' && candidate.hostname === 'localhost' && candidate.port !== '');
  if (!url) {
    const state = resource.state ?? 'unknown';
    throw new StackStartingError(`'${name}' has no http URL on localhost yet (state: ${state}); wait for the stack to start.`, `'${name}' is ${state}`);
  }
  return url;
}

/**
 * @param {string} output What `aspire describe --format Json` printed for this checkout's AppHost.
 * @param {string} appHost The AppHost it was asked about, for the messages.
 * @returns {{flagshipUrl: string, multiSitePort: string}} The stack under test.
 */
export function stackTarget(output, appHost) {
  // With no AppHost running from that path the CLI prints nothing to standard output and still exits 0.
  if (output.trim() === '') {
    throw new Error(`No stack is running from this checkout (${appHost}). Start one with make run, or make run ISOLATED=1 beside another checkout's stack.`);
  }
  let resources;
  try {
    ({ resources } = JSON.parse(output));
  } catch (error) {
    // Only the start of it: the description holds every resource's environment, connection strings included.
    throw new Error(`The Aspire CLI's description of ${appHost} is not JSON (${error.message}); it began: ${output.trim().slice(0, 80)}`);
  }
  if (!Array.isArray(resources)) throw new Error(`The Aspire CLI's description of ${appHost} lists no resources.`);
  // Both sites first, so one that failed is reported at once even while the other is still starting.
  refuseFinalState(resources, ['web', 'multisite']);
  try {
    return {
      flagshipUrl: siteUrl(resources, 'web').origin,
      multiSitePort: siteUrl(resources, 'multisite').port,
    };
  } catch (error) {
    if (error instanceof StackStartingError) refuseFinalState(resources, siteDependencies);
    throw error;
  }
}

/**
 * The stack under test, asked for again while it is starting. Any other failure ends the wait at once.
 * @param {() => string} describe Asks the Aspire CLI, and returns what it printed.
 * @param {string} appHost The AppHost it asks about, for the messages.
 * @param {{now?: () => number, sleep?: (ms: number) => Promise<unknown>, log?: (line: string) => void, limitMs?: number, intervalMs?: number}} [options]
 *   The clock, and the bounds of the wait (ES-043).
 * @returns {Promise<{flagshipUrl: string, multiSitePort: string}>}
 */
export async function waitForStack(
  describe,
  appHost,
  { now = () => performance.now(), sleep = delay, log = console.error, limitMs = 300_000, intervalMs = 5_000 } = {},
) {
  const deadline = now() + limitMs;
  for (let waiting = false; ; waiting = true) {
    try {
      return stackTarget(describe(), appHost);
    } catch (error) {
      if (!(error instanceof StackStartingError)) throw error;
      if (now() + intervalMs > deadline) {
        throw new Error(`The stack did not start within ${limitMs / 1000} seconds; at the last look ${error.status}.`, { cause: error });
      }
      if (!waiting) log(`Waiting up to ${limitMs / 1000} seconds for this checkout's stack to start: ${error.status}.`);
    }
    await sleep(intervalMs);
  }
}

// import.meta.main, not a comparison with process.argv[1]: through a symlinked path the two differ, and the script would
// print nothing and succeed.
if (import.meta.main) {
  const root = join(dirname(fileURLToPath(import.meta.url)), '..');
  const appHost = appHostPath(root);
  const [file, args] = describeCommand(root);
  // ES-043: a bounded wait; describing a running stack takes a few seconds.
  const describe = () => execFileSync(file, args, { cwd: root, encoding: 'utf8', timeout: 60_000, stdio: ['ignore', 'pipe', 'pipe'] });
  try {
    const { flagshipUrl, multiSitePort } = process.argv.includes('--no-wait')
      ? stackTarget(describe(), appHost)
      : await waitForStack(describe, appHost);
    console.log(`${flagshipUrl} ${multiSitePort}`);
  } catch (error) {
    console.error(error.stderr ? `${error.message}\n${error.stderr}` : error.message);
    process.exit(1);
  }
}
