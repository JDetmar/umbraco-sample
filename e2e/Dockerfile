# The pinned Playwright image that scripts/e2e.sh runs the tests in. It is not built; the script reads this FROM line.
# It lives here so Dependabot (docker ecosystem, /e2e) proposes digest updates, and a policy test keeps the
# tag equal to the @playwright/test version in package.json, because the browsers must match the library.
FROM mcr.microsoft.com/playwright:v1.66.0-noble@sha256:34fd38488e4367bb217f88795119f8f07eb2822ee8684d7f24d3430945319bbe
