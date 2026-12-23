// Calls Umbraco's Management API on the flagship of the stack this checkout runs, so a schema change can be made without
// a browser: start `make schema`, save through this script, and uSync writes the files as it does for a save in the back
// office (docs/content-flow.md).
// Usage: node scripts/backoffice.mjs <GET|POST|PUT|DELETE> <path> [body.json]
//   node scripts/backoffice.mjs GET /data-type/<key> > /tmp/type.json     then edit the file
//   node scripts/backoffice.mjs PUT /data-type/<key> /tmp/type.json
// The path is the one after /umbraco/management/api/v1. The key of a type is the Key in its uSync file.
// The answer's body goes to standard output; for a POST that answers with an address, the address does.
// It signs in as the local admin with the password in the AppHost's user secrets, which it never prints. The sites refuse
// concurrent logins, so each call signs that user out of an open back office on this stack.
import { execFileSync } from 'node:child_process';
import { createHash, randomBytes } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { appHostPath, describeCommand, waitForStack } from './local-stack.mjs';

const api = '/umbraco/management/api/v1';
const clientId = 'umbraco-back-office';
const adminEmail = 'admin@example.com';
const passwordKey = 'Parameters:umbraco-admin-password';
const methods = ['GET', 'POST', 'PUT', 'DELETE'];
const localHosts = ['localhost', '127.0.0.1', '[::1]'];

/** The arguments, checked: a method, a path under the Management API, and a JSON body file or none. */
export function parseArguments([method, path, bodyFile, ...rest]) {
  if (!methods.includes(method) || !path?.startsWith('/') || rest.length > 0) {
    throw new Error(`Usage: node scripts/backoffice.mjs <${methods.join('|')}> </path under ${api}> [body.json]`);
  }
  return { method, path, bodyFile };
}

/** @param {string} output What `dotnet user-secrets list --json` printed: JSON between two marker comments. */
export function passwordFrom(output) {
  const password = JSON.parse(output.replaceAll(/^\/\/(BEGIN|END)\s*$/gm, ''))[passwordKey];
  if (!password) throw new Error(`The AppHost's user secrets have no "${passwordKey}"; CLAUDE.md says how to set it.`);
  return password;
}

/**
 * A signed-in back-office session: the login, then the authorization code flow with PKCE, as the browser does it.
 * @returns {Promise<(method: string, path: string, body?: string) => Promise<Response>>} Sends one Management API request.
 */
export async function signIn(site, password, { fetch = globalThis.fetch } = {}) {
  const origin = new URL(site).origin;
  // The password goes to this checkout's own stack and nowhere else.
  if (!localHosts.includes(new URL(site).hostname)) throw new Error(`Refusing to sign in to ${origin}: it is not on this machine.`);
  const cookies = new Map();
  const send = async (path, init = {}) => {
    const headers = { ...init.headers };
    if (cookies.size > 0) headers.cookie = [...cookies].map(([name, value]) => `${name}=${value}`).join('; ');
    // ES-043: a save that touches many types takes seconds, not minutes.
    const response = await fetch(`${origin}${path}`, { ...init, headers, redirect: 'manual', signal: AbortSignal.timeout(120_000) });
    for (const cookie of response.headers.getSetCookie()) {
      const [pair] = cookie.split(';');
      cookies.set(pair.slice(0, pair.indexOf('=')), pair.slice(pair.indexOf('=') + 1));
    }
    return response;
  };

  const login = await send(`${api}/security/back-office/login`, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ username: adminEmail, password }),
  });
  await requireSuccess(login, 'The sign-in');

  const verifier = randomBytes(32).toString('base64url');
  const redirect = `${origin}/umbraco/oauth_complete`;
  const query = new URLSearchParams({
    client_id: clientId,
    redirect_uri: redirect,
    response_type: 'code',
    scope: 'offline_access',
    code_challenge: createHash('sha256').update(verifier).digest('base64url'),
    code_challenge_method: 'S256',
    state: 'script',
  });
  const authorize = await send(`${api}/security/back-office/authorize?${query}`);
  const location = authorize.headers.get('location');
  const code = location && new URL(location, origin).searchParams.get('code');
  if (!code) throw new Error(`The authorization step answered ${authorize.status} with no code.`);

  const token = await send(`${api}/security/back-office/token`, {
    method: 'POST',
    body: new URLSearchParams({ grant_type: 'authorization_code', code, redirect_uri: redirect, client_id: clientId, code_verifier: verifier }),
  });
  await requireSuccess(token, 'The token step');
  const { access_token: accessToken } = await token.json();

  return (method, path, body) =>
    send(`${api}${path}`, {
      method,
      body,
      headers: { authorization: `Bearer ${accessToken}`, ...(body === undefined ? {} : { 'content-type': 'application/json' }) },
    });
}

/** Fails with the status and the site's own explanation, which names the field that a type's body got wrong. */
export async function requireSuccess(response, what) {
  if (!response.ok) throw new Error(`${what} answered ${response.status}: ${await response.text()}`);
}

if (import.meta.main) {
  try {
    const { method, path, bodyFile } = parseArguments(process.argv.slice(2));
    const body = bodyFile === undefined ? undefined : readFileSync(bodyFile, 'utf8');
    if (body !== undefined) JSON.parse(body);
    const root = join(dirname(fileURLToPath(import.meta.url)), '..');
    const run = (file, args) => execFileSync(file, args, { cwd: root, encoding: 'utf8', timeout: 60_000, stdio: ['ignore', 'pipe', 'pipe'] });
    const appHost = appHostPath(root);
    const { flagshipUrl } = await waitForStack(() => run(...describeCommand(root)), appHost);
    const password = passwordFrom(run('dotnet', ['user-secrets', '--project', appHost, 'list', '--json']));
    const call = await signIn(flagshipUrl, password);
    const response = await call(method, path, body);
    await requireSuccess(response, `${method} ${path}`);
    const text = await response.text();
    console.log(text || response.headers.get('location') || `${method} ${path} answered ${response.status}`);
  } catch (error) {
    console.error(error.stderr ? `${error.message}\n${error.stderr}` : error.message);
    process.exit(1);
  }
}
