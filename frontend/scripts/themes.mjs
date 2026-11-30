// The themes (docs/themes.md): one folder per theme under tokens/themes, each with an entry stylesheet under
// src/themes/<name>/site.css. The token build, the bundle build, the size check and the tests all read this list.
import { readdirSync } from 'node:fs';

export const themes = readdirSync(new URL('../tokens/themes/', import.meta.url), { withFileTypes: true })
  .filter((entry) => entry.isDirectory())
  .map((entry) => entry.name)
  .sort();
