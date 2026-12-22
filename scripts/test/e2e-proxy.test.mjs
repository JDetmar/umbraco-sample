// Behind a proxy, the e2e container sends npm to the proxy and its requests to the site straight to the site
// (scripts/e2e.sh, issue 247). The script runs for real, with stand-ins for uname and the container runtime on PATH that
// record what the container would be given; no container or proxy is needed.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFile } from 'node:child_process';
import { chmodSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { delimiter, dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const script = join(root, 'scripts', 'e2e.sh');
const image = /^FROM\s+(\S+)/m.exec(readFileSync(join(root, 'e2e', 'Dockerfile'), 'utf8'))[1];
const proxyNames = ['HTTPS_PROXY', 'HTTP_PROXY', 'https_proxy', 'http_proxy'];
const allNames = [...proxyNames, 'NO_PROXY', 'no_proxy'];
// A proxy URL with credentials in it: it must never reach the command line.
const proxy = 'http://user:secret@proxy.example:3128';

/**
 * Runs scripts/e2e.sh --lighthouse on the platform given, with the case's own variables and nothing else from this
 * process's environment, and returns the runtime the script called, its arguments and the environment it was given.
 */
async function run({ platform, env = {} }) {
  const folder = mkdtempSync(join(tmpdir(), 'e2e-proxy-'));
  try {
    const bin = join(folder, 'bin');
    const record = join(folder, 'record');
    mkdirSync(bin);
    mkdirSync(record);
    writeFileSync(join(bin, 'uname'), `#!/usr/bin/env bash\necho ${platform}\n`);
    const runtime = [
      '#!/usr/bin/env bash',
      'basename "$0" > "$E2E_PROXY_TEST_RECORD/runtime"',
      'printf \'%s\\n\' "$@" > "$E2E_PROXY_TEST_RECORD/args"',
      'env > "$E2E_PROXY_TEST_RECORD/env"',
      'exit 0',
      '',
    ].join('\n');
    writeFileSync(join(bin, 'docker'), runtime);
    writeFileSync(join(bin, 'podman'), runtime);
    for (const name of ['uname', 'docker', 'podman']) chmodSync(join(bin, name), 0o755);

    const childEnv = {
      PATH: `${bin}${delimiter}${process.env.PATH}`,
      HOME: folder,
      E2E_BASE_URL: 'http://localhost:43835',
      E2E_MULTISITE_PORT: '43836',
      E2E_PROXY_TEST_RECORD: record,
      ...env,
    };
    const result = await new Promise((resolve) => {
      // ES-043: a bounded wait; the script returns as soon as the stand-in does.
      execFile('bash', [script, '--lighthouse'], { cwd: root, env: childEnv, timeout: 30_000 }, (error, stdout, stderr) =>
        resolve({ code: error ? (error.code ?? 'killed') : 0, stdout, stderr }));
    });
    assert.equal(result.code, 0, `scripts/e2e.sh failed: ${result.stderr}`);
    assert.ok(existsSync(join(record, 'args')), 'The container runtime was not called.');
    const args = readFileSync(join(record, 'args'), 'utf8').replace(/\n$/, '').split('\n');
    const recordedEnv = new Map();
    for (const line of readFileSync(join(record, 'env'), 'utf8').split('\n')) {
      const at = line.indexOf('=');
      if (at > 0) recordedEnv.set(line.slice(0, at), line.slice(at + 1));
    }
    const options = envOptions(args);
    // In every case, the proxy and bypass variables pass by name only (-e NAME), and no proxy URL is on the command line.
    for (const { name, value } of options) {
      if (allNames.includes(name)) assert.equal(value, undefined, `${name} is passed with its value: ${name}=${value}`);
    }
    for (const name of proxyNames) if (env[name]) assertNothingOnTheCommandLine(args, [env[name]]);
    return {
      runtime: readFileSync(join(record, 'runtime'), 'utf8').trim(),
      args,
      options,
      container: containerEnv(options, recordedEnv),
    };
  } finally {
    rmSync(folder, { recursive: true, force: true });
  }
}

/**
 * The environment options before the image, read the way Docker and Podman (both pflag) read them: -e X, -eX, -e=X,
 * --env X and --env=X. NAME=value (even an empty value) sets NAME; a bare NAME has no value of its own.
 */
function envOptions(args) {
  const options = [];
  const end = args.indexOf(image);
  assert.notEqual(end, -1, `The image ${image} is not in the arguments.`);
  for (let i = 0; i < end; i++) {
    let option;
    if (args[i] === '-e' || args[i] === '--env') option = args[++i];
    else if (args[i].startsWith('--env=')) option = args[i].slice('--env='.length);
    else if (args[i].startsWith('-e')) option = args[i].slice(2).replace(/^=/, '');
    else continue;
    const at = option.indexOf('=');
    options.push(at >= 0 ? { name: option.slice(0, at), value: option.slice(at + 1) } : { name: option, value: undefined });
  }
  return options;
}

/**
 * The environment the container gets: NAME=value sets NAME, and a bare NAME takes its value from the caller's
 * environment (or is left out when the caller has none).
 */
function containerEnv(options, recordedEnv) {
  const env = new Map();
  for (const { name, value } of options) {
    if (value !== undefined) env.set(name, value);
    else if (recordedEnv.has(name)) env.set(name, recordedEnv.get(name));
  }
  return env;
}

/** The bypass list's values, and the proxy itself, pass by name only: no argument holds any of them. */
function assertNothingOnTheCommandLine(args, values) {
  for (const value of values) {
    for (const arg of args) assert.ok(!arg.includes(value), `'${value}' is on the command line: ${arg}`);
  }
}

test('Docker on macOS: the container bypasses the proxy for the site as host.docker.internal', async () => {
  const { runtime, args, container } = await run({ platform: 'Darwin', env: { HTTPS_PROXY: proxy } });
  assert.equal(runtime, 'docker');
  assert.equal(container.get('HTTPS_PROXY'), proxy);
  assert.equal(container.get('NO_PROXY'), 'localhost,.localhost,127.0.0.1,host.docker.internal');
  assert.equal(container.get('no_proxy'), 'localhost,.localhost,127.0.0.1,host.docker.internal');
  assertNothingOnTheCommandLine(args, [proxy, 'proxy.example', '127.0.0.1', 'host.docker.internal']);
});

test('Podman on macOS: the container bypasses the proxy for the site as host.containers.internal', async () => {
  const { runtime, args, container } = await run({ platform: 'Darwin', env: { HTTPS_PROXY: proxy, CONTAINER_RUNTIME: 'podman' } });
  assert.equal(runtime, 'podman');
  assert.equal(container.get('HTTPS_PROXY'), proxy);
  assert.equal(container.get('NO_PROXY'), 'localhost,.localhost,127.0.0.1,host.containers.internal');
  assert.equal(container.get('no_proxy'), 'localhost,.localhost,127.0.0.1,host.containers.internal');
  assertNothingOnTheCommandLine(args, [proxy, 'proxy.example', '127.0.0.1', 'host.containers.internal']);
});

test('Linux: the container shares the host network and bypasses the proxy for localhost', async () => {
  const { runtime, args, container } = await run({ platform: 'Linux', env: { HTTPS_PROXY: proxy } });
  assert.equal(runtime, 'docker');
  assert.ok(args.includes('--network'), 'On Linux the container shares the host network.');
  assert.equal(container.get('NO_PROXY'), 'localhost,.localhost,127.0.0.1,localhost');
  assert.equal(container.get('no_proxy'), 'localhost,.localhost,127.0.0.1,localhost');
  assertNothingOnTheCommandLine(args, [proxy, 'proxy.example', '127.0.0.1']);
});

test("an existing NO_PROXY is kept and extended, and no_proxy starts from it when it has none", async () => {
  const { args, container } = await run({ platform: 'Darwin', env: { HTTP_PROXY: proxy, NO_PROXY: 'corp.example' } });
  assert.equal(container.get('NO_PROXY'), 'corp.example,localhost,.localhost,127.0.0.1,host.docker.internal');
  assert.equal(container.get('no_proxy'), 'corp.example,localhost,.localhost,127.0.0.1,host.docker.internal');
  assertNothingOnTheCommandLine(args, [proxy, 'corp.example']);
});

test('an existing no_proxy alone is the start of both', async () => {
  const { container } = await run({ platform: 'Darwin', env: { http_proxy: proxy, no_proxy: 'corp.example' } });
  assert.equal(container.get('NO_PROXY'), 'corp.example,localhost,.localhost,127.0.0.1,host.docker.internal');
  assert.equal(container.get('no_proxy'), 'corp.example,localhost,.localhost,127.0.0.1,host.docker.internal');
});

test('NO_PROXY and no_proxy each keep their own value when both are set', async () => {
  const { args, container } = await run({ platform: 'Darwin', env: { HTTPS_PROXY: proxy, NO_PROXY: 'a.example', no_proxy: 'b.example' } });
  assert.equal(container.get('NO_PROXY'), 'a.example,localhost,.localhost,127.0.0.1,host.docker.internal');
  assert.equal(container.get('no_proxy'), 'b.example,localhost,.localhost,127.0.0.1,host.docker.internal');
  assertNothingOnTheCommandLine(args, ['a.example', 'b.example']);
});

test("a NO_PROXY of '*' is left alone, and no_proxy starts from it", async () => {
  const { container } = await run({ platform: 'Darwin', env: { HTTPS_PROXY: proxy, NO_PROXY: '*' } });
  assert.equal(container.get('NO_PROXY'), '*');
  assert.equal(container.get('no_proxy'), '*');
});

for (const name of proxyNames) {
  test(`${name} alone counts as a proxy: it reaches the container, with the site in both bypass lists`, async () => {
    const { args, container } = await run({ platform: 'Darwin', env: { [name]: proxy } });
    assert.equal(container.get(name), proxy);
    for (const other of proxyNames.filter((n) => n !== name)) assert.equal(container.has(other), false, `${other} was not set.`);
    assert.equal(container.get('NO_PROXY'), 'localhost,.localhost,127.0.0.1,host.docker.internal');
    assert.equal(container.get('no_proxy'), 'localhost,.localhost,127.0.0.1,host.docker.internal');
    assertNothingOnTheCommandLine(args, [proxy, '127.0.0.1']);
  });
}

test('with no proxy set the container gets no proxy variable, even when the machine has a NO_PROXY', async () => {
  const { options, container } = await run({ platform: 'Darwin', env: { NO_PROXY: 'corp.example', no_proxy: 'corp.example' } });
  for (const name of allNames) assert.equal(container.has(name), false, `The container was given ${name}.`);
  // Not in any form either: bare, or as an assignment with or without a value.
  for (const { name } of options) assert.ok(!allNames.includes(name), `An option names ${name}.`);
});
