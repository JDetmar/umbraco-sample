# The pinned Playwright image that scripts/e2e.sh runs the tests in. It is not built; the script reads this FROM line.
# It lives here so Dependabot (docker ecosystem, /e2e) proposes digest updates, and a policy test keeps the
# tag equal to the @playwright/test version in package.json, because the browsers must match the library.
FROM mcr.microsoft.com/playwright:v1.65.2-noble@sha256:d25b33f3d4d72b7cdc149823ebe8ced8df5d9cd2ceb543cfc92e1bfac071d2e5
