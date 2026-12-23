// scripts/backoffice.mjs signs in to this checkout's own stack as the back office does, and sends one request.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { parseArguments, passwordFrom, requireSuccess, signIn } from '../backoffice.mjs';

const site = 'http://localhost:43835';
const password = 'a made-up "password" // for the test';

/** Stands in for the site's sign-in, and records every request. */
function fakeSite({ login = 200, location = '/umbraco/oauth_complete?code=the-code&state=script' } = {}) {
  const requests = [];
  const answers = {
    login: () => new Response(null, { status: login, headers: [['set-cookie', 'UMB_UCONTEXT=signed=in; path=/; httponly']] }),
    authorize: () => new Response(null, { status: 302, headers: { location } }),
    token: () => new Response(JSON.stringify({ access_token: 'placeholder' }), { headers: [['set-cookie', '__Host-umbAccessToken=real; path=/; secure']] }),
  };
  const fetch = async (url, init) => {
    requests.push({ url: new URL(url), ...init });
    return (answers[new URL(url).pathname.split('/').at(-1)] ?? (() => new Response('{}')))();
  };
  return { fetch, requests };
}

test('it signs in with PKCE and sends the request with the token and every cookie', async () => {
  const { fetch, requests } = fakeSite();
  const call = await signIn(site, password, { fetch });
  await call('PUT', '/data-type/some-key', '{"name":"Tone"}');

  const [login, authorize, token, save] = requests;
  assert.deepEqual(JSON.parse(login.body), { username: 'admin@example.com', password });
  assert.equal(login.headers.cookie, undefined);
  assert.equal(token.body.get('code'), 'the-code');
  assert.equal(
    authorize.url.searchParams.get('code_challenge'),
    createHash('sha256').update(token.body.get('code_verifier')).digest('base64url'),
  );
  assert.equal(save.method, 'PUT');
  assert.equal(save.url.href, `${site}/umbraco/management/api/v1/data-type/some-key`);
  assert.equal(save.body, '{"name":"Tone"}');
  assert.equal(save.headers.authorization, 'Bearer placeholder');
  assert.equal(save.headers.cookie, 'UMB_UCONTEXT=signed=in; __Host-umbAccessToken=real');
});

test('it never sends the password off this machine', async () => {
  for (const elsewhere of ['https://www.example.com', 'http://localhost.example.com:43835', 'http://10.0.0.1']) {
    const { fetch, requests } = fakeSite();
    await assert.rejects(signIn(elsewhere, password, { fetch }), /not on this machine/);
    assert.equal(requests.length, 0);
  }
});

test('a refused sign-in stops there, without the password in the message', async () => {
  const { fetch, requests } = fakeSite({ login: 401 });
  await assert.rejects(signIn(site, password, { fetch }), (error) => /sign-in answered 401/.test(error.message) && !error.message.includes(password));
  assert.equal(requests.length, 1);
  await assert.rejects(signIn(site, password, { fetch: fakeSite({ location: '/umbraco/login?error=x' }).fetch }), /answered 302 with no code/);
});

test("a refused save reports the site's explanation", async () => {
  await assert.rejects(requireSuccess(new Response('Invalid property type alias', { status: 400 }), 'PUT /x'), /PUT \/x answered 400: Invalid property type alias/);
});

test('it reads the password from the output of dotnet user-secrets, marker comments included', () => {
  const output = `//BEGIN\n${JSON.stringify({ 'Parameters:umbraco-admin-password': password }, null, 2)}\n//END\n`;
  assert.equal(passwordFrom(output), password);
  assert.equal(passwordFrom(output.replaceAll('\n', '\r\n')), password);
  assert.throws(() => passwordFrom('//BEGIN\n{}\n//END\n'), /have no "Parameters:umbraco-admin-password"/);
});

test('it takes a known method, a path and at most one body file', () => {
  assert.deepEqual(parseArguments(['PUT', '/data-type/key', 'body.json']), { method: 'PUT', path: '/data-type/key', bodyFile: 'body.json' });
  for (const wrong of [[], ['PATCH', '/x'], ['GET'], ['GET', 'http://elsewhere/x'], ['PUT', '/x', 'a', 'b']]) {
    assert.throws(() => parseArguments(wrong), /^Error: Usage:/);
  }
});
