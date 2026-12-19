# The pinned Playwright image that scripts/e2e.sh runs the tests in. It is not built; the script reads this FROM line.
# It lives here so Dependabot (docker ecosystem, /e2e) proposes digest updates, and a policy test keeps the
# tag equal to the @playwright/test version in package.json, because the browsers must match the library.
FROM mcr.microsoft.com/playwright:v1.66.1-noble@sha256:6e51ecafc37cbc4a35e851b5610767561f89e7f0de7d2e91032b74a24f854199
