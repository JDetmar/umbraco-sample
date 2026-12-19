// The guard that the commit job of dependabot-lockfiles.yml runs before it pushes with the GitHub App token
// (scripts/lockfiles-apply.sh, ADR 0037): each case builds a diff in a scratch repository the way the regenerate job
// does, or crafts one as a compromised regenerate job could, and checks what the guard leaves in the index.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync, spawnSync } from 'node:child_process';
import { mkdtempSync, rmSync, writeFileSync, mkdirSync, unlinkSync, symlinkSync, chmodSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const guard = join(dirname(fileURLToPath(import.meta.url)), '..', 'lockfiles-apply.sh');

const git = (cwd, ...args) => execFileSync('git', args, { cwd, encoding: 'utf8' });

/** A repository with a project file and its lock file, committed; returns its path. */
function repository() {
  const dir = mkdtempSync(join(tmpdir(), 'lockfiles-apply-'));
  git(dir, 'init', '--quiet');
  git(dir, 'config', 'user.name', 'test');
  git(dir, 'config', 'user.email', 'test@example.invalid');
  git(dir, 'config', 'commit.gpgsign', 'false');
  mkdirSync(join(dir, 'src'));
  writeFileSync(join(dir, 'src', 'App.csproj'), '<Project />\n');
  writeFileSync(join(dir, 'src', 'packages.lock.json'), '{ "version": 1 }\n');
  git(dir, 'add', '-A');
  git(dir, 'commit', '--quiet', '-m', 'base');
  return dir;
}

/** Makes the change in the working tree, takes the diff as the regenerate job does, and resets the tree. */
function diffOf(dir, change, { binary = true } = {}) {
  change(dir);
  git(dir, 'add', '--intent-to-add', '-A');
  const patch = git(dir, 'diff', ...(binary ? ['--binary'] : []), '-M', 'HEAD');
  git(dir, 'reset', '--quiet', '--hard');
  git(dir, 'clean', '--quiet', '-fd');
  const file = join(dir, '..', `${dir.split('/').pop()}.patch`);
  writeFileSync(file, patch);
  return file;
}

function run(dir, patch) {
  const result = spawnSync('bash', [guard, patch], { cwd: dir, encoding: 'utf8' });
  const staged = git(dir, 'diff', '--cached', '--no-renames', '--name-status').trim();
  rmSync(dir, { recursive: true, force: true });
  rmSync(patch, { force: true });
  return { status: result.status, stderr: result.stderr, staged };
}

test('a modified lock file is staged', () => {
  const dir = repository();
  const patch = diffOf(dir, (d) => writeFileSync(join(d, 'src', 'packages.lock.json'), '{ "version": 2 }\n'));
  const result = run(dir, patch);
  assert.equal(result.status, 0, result.stderr);
  assert.equal(result.staged, 'M\tsrc/packages.lock.json');
});

test('a new lock file is staged', () => {
  const dir = repository();
  const patch = diffOf(dir, (d) => {
    mkdirSync(join(d, 'tests'));
    writeFileSync(join(d, 'tests', 'packages.lock.json'), '{ "version": 1 }\n');
  });
  const result = run(dir, patch);
  assert.equal(result.status, 0, result.stderr);
  assert.equal(result.staged, 'A\ttests/packages.lock.json');
});

const refused = [
  ['a change to another file', (d) => writeFileSync(join(d, 'src', 'App.csproj'), '<Project Sdk="x" />\n')],
  ['a lock file beside another change', (d) => {
    writeFileSync(join(d, 'src', 'packages.lock.json'), '{ "version": 2 }\n');
    writeFileSync(join(d, 'src', 'App.csproj'), '<Project Sdk="x" />\n');
  }],
  ['a rename onto a lock-file path', (d) => {
    unlinkSync(join(d, 'src', 'packages.lock.json'));
    git(d, 'mv', 'src/App.csproj', 'src/packages.lock.json');
  }],
  ['a deleted lock file', (d) => unlinkSync(join(d, 'src', 'packages.lock.json'))],
  ['a lock file made executable', (d) => chmodSync(join(d, 'src', 'packages.lock.json'), 0o755)],
  ['a new lock file that is a symbolic link', (d) => {
    mkdirSync(join(d, 'tests'));
    symlinkSync('../src/App.csproj', join(d, 'tests', 'packages.lock.json'));
  }],
  ['a binary lock file', (d) => writeFileSync(join(d, 'src', 'packages.lock.json'), Buffer.from([0, 1, 2, 0, 255]))],
];

for (const [name, change] of refused) {
  test(`${name} is refused and nothing is staged`, () => {
    const dir = repository();
    const patch = diffOf(dir, change);
    const result = run(dir, patch);
    assert.notEqual(result.status, 0, `the guard accepted ${name}`);
    assert.equal(result.staged, '');
  });
}

test('an empty diff is refused', () => {
  const dir = repository();
  const patch = diffOf(dir, () => {});
  const result = run(dir, patch);
  assert.notEqual(result.status, 0);
  assert.equal(result.staged, '');
});
