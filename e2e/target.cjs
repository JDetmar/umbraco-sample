// The stack under test. scripts/e2e.sh chooses it, the stack this checkout runs (scripts/local-stack.mjs), prints it and
// passes it in; this is the only place the tests read it. There is deliberately no default here: a silent default once
// tested the stack of another checkout on the same machine. CommonJS, so lighthouserc.cjs can require it and the ES
// modules import it.
function required(name) {
  const value = process.env[name];
  if (!value) throw new Error(`${name} is not set. Run the tests through make e2e (scripts/e2e.sh), which chooses the stack to test.`);
  return value;
}

/** The flagship's base URL, without a trailing slash. */
exports.baseUrl = required('E2E_BASE_URL').replace(/\/$/, '');
/** The port the multi-site host's *.localhost sites answer on. */
exports.multiSitePort = required('E2E_MULTISITE_PORT');
