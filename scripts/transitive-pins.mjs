// Transitive pins (ES-015, ES-016): a `PackageVersion` for a package no project references directly exists only to lift
// a transitive package to a patched release. Central transitive pinning applies it wherever the package arrives, and
// the lock file marks it `CentralTransitive`. Once the packages that bring it in request that release themselves, the
// pin does nothing but hide the next change, so it must go. This finds such pins from the committed lock files alone.
//
// NuGet resolves a transitive package to the highest lower bound its parents request, so a pin is no longer needed
// when, in every lock file that applies it, some parent already requests the pinned version or later. That model
// leaves out nearest-wins and downgrade errors (NU1605), so the finding is a prompt to remove the pin and restore:
// if the resolved version or hash then changes, or restore fails, keep the pin and list it in `kept` with the ledger
// entry that says why.
import { compareVersions, lowestAllowed, parseVersion } from './nuget-version.mjs';

const key = (name) => name.toLowerCase();

/**
 * @param {Array<{path: string, json: any}>} lockFiles The committed packages.lock.json files.
 * @param {Record<string, string>} kept Pins kept on purpose although a parent requests their version, by package name,
 *   each with the ledger entry that records why.
 * @returns {Array<{name: string, version: string, files: string[], requestedBy: string[]}>} Pins that can be removed.
 */
export function removablePins(lockFiles, kept = {}) {
  const keep = new Set(Object.keys(kept).map(key));
  const direct = new Set();
  for (const { path, json } of lockFiles) {
    if (!json || typeof json.dependencies !== 'object') throw new Error(`${path} is not a NuGet lock file`);
    for (const framework of Object.values(json.dependencies)) {
      for (const [name, entry] of Object.entries(framework)) if (entry.type === 'Direct') direct.add(key(name));
    }
  }

  const pins = new Map();
  for (const { path, json } of lockFiles) {
    for (const framework of Object.values(json.dependencies)) {
      for (const [name, entry] of Object.entries(framework)) {
        // A package some project references directly is a dependency, not a pin.
        if (entry.type !== 'CentralTransitive' || direct.has(key(name))) continue;
        const pinned = parseVersion(entry.resolved);
        const parents = Object.entries(framework)
          .filter(([, parent]) => parent.type !== 'Project')
          .flatMap(([parentName, parent]) =>
            Object.entries(parent.dependencies ?? {})
              .filter(([dependency]) => key(dependency) === key(name))
              .map(([, range]) => ({ parentName, lowest: lowestAllowed(range) })));
        const needed = !parents.some(({ lowest }) => compareVersions(lowest, pinned) >= 0);
        const pin = pins.get(key(name)) ?? { name, version: entry.resolved, files: [], requestedBy: new Set(), needed: false };
        pins.set(key(name), pin);
        pin.needed ||= needed;
        if (!pin.files.includes(path)) pin.files.push(path);
        for (const { parentName, lowest } of parents) pin.requestedBy.add(`${parentName} ${lowest.text}`);
      }
    }
  }

  return [...pins.values()]
    .filter((pin) => !pin.needed && !keep.has(key(pin.name)))
    .map(({ name, version, files, requestedBy }) => ({ name, version, files, requestedBy: [...requestedBy].sort() }));
}
