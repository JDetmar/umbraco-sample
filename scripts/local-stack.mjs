// Finds the stack this checkout runs (make run, or make run ISOLATED=1 beside another checkout's stack), so the e2e,
// Lighthouse and smoke targets test it and never another checkout's. It asks the Aspire CLI to describe the AppHost at
// this checkout's own path: the CLI answers only for an AppHost started from that path, and says nothing when none is
// running, so there is no default to fall back to. In isolated mode the ports change on every start, which is why they
// are read here rather than written anywhere.
// Usage: node scripts/local-stack.mjs    prints "<flagship base URL> <multi-site host port>" on one line
import { execFileSync } from 'node:child_process';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

/** The AppHost project of the checkout that holds this script. */
export const appHostPath = (root) => join(root, 'src', 'UmbracoSample.AppHost', 'UmbracoSample.AppHost.csproj');

/** The Aspire CLI call that describes this checkout's stack: the pinned local tool, asked about this AppHost only. */
export const describeCommand = (root) => [
  'dotnet',
  ['aspire', 'describe', '--apphost', appHostPath(root), '--format', 'Json', '--non-interactive', '--nologo'],
];

/**
 * The plain http URL of a site resource: the endpoint's own URL on localhost, not one of the *.localhost hostnames
 * the AppHost lists beside it (AppHost.cs, BindLocalSites).
 */
function siteUrl(resources, name) {
  const resource = resources.find((candidate) => candidate.displayName === name);
  if (!resource) throw new Error(`The running stack has no '${name}' resource.`);
  const url = (resource.urls ?? [])
    .map((entry) => new URL(entry.url))
    .find((candidate) => candidate.protocol === 'http:' && candidate.hostname === 'localhost' && candidate.port !== '');
  if (!url) throw new Error(`'${name}' has no http URL on localhost yet (state: ${resource.state ?? 'unknown'}); wait for the stack to start.`);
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
  return {
    flagshipUrl: siteUrl(resources, 'web').origin,
    multiSitePort: siteUrl(resources, 'multisite').port,
  };
}

// import.meta.main, not a comparison with process.argv[1]: through a symlinked path the two differ, and the script would
// print nothing and succeed.
if (import.meta.main) {
  const root = join(dirname(fileURLToPath(import.meta.url)), '..');
  const [file, args] = describeCommand(root);
  try {
    // ES-043: a bounded wait; describing a running stack takes a few seconds.
    const output = execFileSync(file, args, { cwd: root, encoding: 'utf8', timeout: 60_000, stdio: ['ignore', 'pipe', 'pipe'] });
    const { flagshipUrl, multiSitePort } = stackTarget(output, appHostPath(root));
    console.log(`${flagshipUrl} ${multiSitePort}`);
  } catch (error) {
    console.error(error.stderr ? `${error.message}\n${error.stderr}` : error.message);
    process.exit(1);
  }
}
