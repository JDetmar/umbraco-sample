# Setup
What the sandbox lacks and the way around it. No Docker is covered in [conventions](conventions.md).

- Cold validate outlasts the Bash tool: on a cold sandbox the first `make format` plus `bash .factory/test.sh` took about 20 minutes (the lock-file check, `dotnet format --verify-no-changes` and `npm ci` alone filled the first 10), past the 600 s foreground limit; warm, it takes about 3 minutes. Run `make format` on its own, then start `bash .factory/test.sh > <log> 2>&1` with `run_in_background` (or a Monitor until-loop) from the start, not as a foreground call followed by `sleep` loops. Source: [#237](https://github.com/JDetmar/umbraco-sample/issues/237).
