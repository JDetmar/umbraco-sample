# 0040. Docker inside factory runs

- Status: Accepted by the owner on 2026-12-23 ([PR #291](https://github.com/JDetmar/umbraco-sample/pull/291))
- Date: 2026-12-23
- Decider: owner
- Clauses: ES-005, ES-019, ES-040, ES-053, ES-054. Amends ADR 0035, which runs the factory in a container without Docker.

## Context

ADR 0035 kept Docker out of factory runs, because the ways it considered, the host's socket or a privileged container, give an unattended run too much reach.
The cost has grown. A run cannot start the Aspire stack, so it cannot regenerate a visual baseline or a type record, export a schema change or run the integration tests. Any issue that changes how a page looks stops until the owner runs those steps, and a failure in a Docker suite shows only after the pull request opens.

A container runtime made for this, Sysbox, gives a container its own Docker daemon without either. Root inside the container is an ordinary user on the host.

## Alternatives considered

- **Keep Docker out, and regenerate baselines in a GitHub Actions job.** No new software where runs execute, but it needs a workflow and a hand-over of files for each kind of generated file, takes a round trip per attempt, and helps no other check.
- **The host's Docker socket, or a privileged container.** Works, and makes an unattended agent root on the host.
- **Rootless Podman in an ordinary container.** Tried and refused: an ordinary container may not create the user namespace it needs.
- **A virtual machine per run.** The strongest isolation, and not something the factory's runner can start today.
- **Sysbox.** Chosen.

## Decision

Factory runs have their own Docker, started by `.factory/setup.sh` with `sudo start-docker`.

- `make validate` stays the proof of done (`.factory/test.sh`), and the Docker suites stay required checks in GitHub Actions. A run uses Docker for what its change needs: regenerating baselines, exporting the schema, or running the integration tests before it opens the pull request.
- `.factory/setup.sh` sets a random admin password in the sandbox's own user secrets, so `make run` and `make schema` work as documented. It is never printed and goes with the sandbox.
- The rules for generated files do not change. A run looks at every changed image and record and says why in the pull request, and the owner merges it: a pull request that changes a baseline is never merged unattended.
- Runs never get the host's Docker socket or a privileged container.

## Consequences

- An issue that changes how a page looks can reach a pull request with its baselines, without the owner.
- Tried on 2026-12-23 on throwaway machines, with 4 CPUs and 8 GB per sandbox: `make e2e-update-snapshots`, `make e2e` and `make test-integration` passed, alone and with two sandboxes at once, and in the run where the result was compared the regenerated baselines matched the committed ones. Memory in use peaked at about 4.5 GB per sandbox.
- Each run that uses the stack pulls its images again, because its Docker starts empty, and needs more memory and disk.
- `make schema` was tried the same way, with the changes saved through the back office's own API instead of a browser: uSync wrote the expected files, and `make run` then started from them with the new type in place.
- The sandbox still shares the host's kernel, so this is weaker isolation than a virtual machine, and Sysbox has to be kept patched on the host.
- A host without Sysbox fails at `.factory/setup.sh`, before an agent starts. Merge this only once the factory's host and image have both.
- Revisit if a run is found to have reached outside its sandbox, or if the factory's runner can start a virtual machine per run.
