# Run log
- 2026-12-21, issue 223: search rate limit per client on both hosts (closes DEV-021); ClientIdentity moved to Security; make validate green; integration and e2e left to CI.
- 2026-12-21, issue 223, review round 1: search classified by resolved template, limiter moved to a post-routing pipeline filter ahead of the output cache, refusal-logging claims removed; make validate green.
- 2026-12-21, issue 223, review round 2: no-limit lead-form policy with the form off (routed controller test), integration test proves the alternate templates render inside one window, ledger marks the integration evidence pending CI; make validate green.
- 2026-12-21, issue 223, review round 3: no capacity bound on the per-client limiter's partitions recorded as gap DEV-031 for the owner (every framework bound changes who is refused); post-deployment diagnosis plan in docs/components/search.md; sharper integration oracle; make validate green.
