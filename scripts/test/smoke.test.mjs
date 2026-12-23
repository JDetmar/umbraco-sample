// The post-deployment smoke test (scripts/smoke.sh) run against a fake site that passes every check, with one answer
// changed per case, so each case shows that check alone deciding the result.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFile } from 'node:child_process';
import { createServer } from 'node:http';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { promisify } from 'node:util';
import { gzipSync } from 'node:zlib';

const smoke = join(dirname(fileURLToPath(import.meta.url)), '..', 'smoke.sh');
const listPath = '/umbraco/governance/pages.csv';

const page = (status = 200) => ({
  status,
  headers: {
    'content-type': 'text/html; charset=utf-8',
    'content-security-policy': "default-src 'self'; frame-ancestors 'self'",
    'x-content-type-options': 'nosniff',
  },
  body: '<link rel="stylesheet" href="/dist/theme.css"><link rel="icon" type="image/svg+xml" href="/dist/icon-plain.svg"><a class="skip-link" href="#main">Skip</a>',
});

const videoPath = '/media/sample/v2/background.mp4';

/** A 5,000-byte video as the site serves it: one range on its own, several ranges as the whole file. */
const video = (request) => {
  const headers = { 'content-type': 'video/mp4', 'x-content-type-options': 'nosniff', 'cross-origin-resource-policy': 'same-site' };
  const file = Buffer.alloc(5000);
  return request.headers.range === 'bytes=0-1023'
    ? { status: 206, headers: { ...headers, 'content-range': 'bytes 0-1023/5000' }, body: file.subarray(0, 1024) }
    : { status: 200, headers, body: file };
};

/**
 * The answers of a healthy site, by path; the governance list's answer is the one each case sets. With
 * <code>videoAnswer</code> its home page shows a sample image too, and that function answers for the video beside it.
 */
function healthySite(list, videoAnswer) {
  return (request) => {
    const path = new URL(request.url, 'http://site').pathname;
    switch (path) {
      case '/health/live':
      case '/health/ready':
      case '/health/schema':
        return { status: 200, body: 'Healthy' };
      case '/':
        return videoAnswer ? { ...page(), body: `${page().body}<img src="/media/sample/v2/hero-home.png" alt="">` } : page();
      case '/media/sample/v2/hero-home.png':
        return { status: 200, headers: { 'content-type': 'image/png' } };
      case videoPath:
        return videoAnswer(request);
      case '/dist/theme.css':
        return /gzip/.test(request.headers['accept-encoding'] ?? '')
          ? { status: 200, headers: { 'content-encoding': 'gzip' }, body: gzipSync(':root { --color-text: #000; }') }
          : { status: 200, body: ':root { --color-text: #000; }' };
      case '/dist/icon-plain.svg':
        return { status: 200, headers: { 'content-type': 'image/svg+xml' }, body: '<svg xmlns="http://www.w3.org/2000/svg"/>' };
      case '/favicon.ico':
        return { status: 302, headers: { location: '/dist/icon-plain.svg' } };
      case '/dist/site.js':
        return { status: 200, body: 'button.setAttribute("aria-expanded", "true");' };
      case '/umbraco/management/api/v1/security/back-office/authorize':
        return { status: 302, headers: { location: '/umbraco/login?returnUrl=%2F' } };
      case listPath:
        return list;
      default:
        return page(404);
    }
  };
}

async function runSmoke(list, videoAnswer) {
  const answer = healthySite(list, videoAnswer);
  const server = createServer((request, response) => {
    const { status, headers = {}, body = '' } = answer(request);
    response.writeHead(status, headers);
    response.end(body);
  });
  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  try {
    const url = `http://127.0.0.1:${server.address().port}`;
    return await promisify(execFile)('bash', [smoke, url], { env: { ...process.env, SMOKE_RETRIES: '0' } }).then(
      ({ stdout, stderr }) => ({ code: 0, stdout, stderr }),
      (error) => ({ code: error.code, stdout: error.stdout, stderr: error.stderr }),
    );
  } finally {
    await new Promise((resolve) => server.close(resolve));
  }
}

test('an empty 401 for an anonymous request to the governance list passes', async () => {
  const result = await runSmoke({ status: 401 });
  assert.equal(result.code, 0, result.stderr);
  assert.match(result.stdout, /ok {3}\/umbraco\/governance\/pages\.csv refuses an anonymous request/);
  assert.match(result.stdout, /Smoke test passed/);
});

const refusedCases = [
  ['the list sent to anyone', { status: 200, headers: { 'content-type': 'text/csv; charset=utf-8' }, body: '﻿Site,Page\r\n' }],
  ['a redirect to the sign-in page', { status: 302, headers: { location: '/umbraco/login' } }],
  ['a 401 that still carries page data', { status: 401, body: 'Site,Page\r\nHome,Home\r\n' }],
  ['a 403, which says the caller is known', { status: 403 }],
];

for (const [name, list] of refusedCases) {
  test(`${name} fails the smoke test`, async () => {
    const result = await runSmoke(list);
    assert.notEqual(result.code, 0, `the smoke test passed: ${result.stdout}`);
    assert.match(result.stderr, /FAIL \/umbraco\/governance\/pages\.csv: expected an empty 401 with no redirect/);
  });
}

test('a site without the sample content skips the video', async () => {
  const result = await runSmoke({ status: 401 });
  assert.match(result.stdout, /skip no sample image on the home page, so no sample video either/);
});

test('a sample video served by range passes', async () => {
  const result = await runSmoke({ status: 401 }, video);
  assert.equal(result.code, 0, result.stderr);
  assert.match(result.stdout, /ok {3}\/media\/sample\/v2\/background\.mp4 is served by range/);
});

/** The healthy answer to a request for one range, changed. */
const oneRange = (change) => (request) => {
  const answer = video(request);
  return answer.status === 206 ? change(answer) : answer;
};
const withHeader = (name, value) => oneRange((answer) => ({ ...answer, headers: { ...answer.headers, [name]: value } }));

const videoCases = [
  ['a video that is not there', () => ({ status: 404 }), /expected 1024 bytes of video\/mp4/],
  ['a store that ignores the range', (request) => video({ ...request, headers: {} }), /expected 1024 bytes of video\/mp4/],
  ['a video served as something else', withHeader('content-type', 'application/octet-stream'), /expected 1024 bytes of video\/mp4/],
  ['a video a browser may sniff', withHeader('x-content-type-options', 'none'), /expected 1024 bytes of video\/mp4/],
  ['a video any site may embed', withHeader('cross-origin-resource-policy', 'cross-origin'), /expected 1024 bytes of video\/mp4/],
  ['overlapping ranges that multiply the file', (request) => {
    const answer = video(request);
    return answer.status === 206 ? answer : { ...answer, status: 206, body: Buffer.alloc(20_000) };
  }, /four overlapping ranges of a 5000-byte file/],
];

for (const [name, answer, message] of videoCases) {
  test(`${name} fails the smoke test`, async () => {
    const result = await runSmoke({ status: 401 }, answer);
    assert.notEqual(result.code, 0, `the smoke test passed: ${result.stdout}`);
    assert.match(result.stderr, message);
  });
}
