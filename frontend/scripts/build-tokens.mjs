// Design tokens (ARC-05, docs/themes.md): the shared base in tokens/base plus one theme from tokens/themes/<name>
// become that theme's CSS custom properties (build/<name>/tokens.css) and a flat JSON copy for the tests.
import StyleDictionary from 'style-dictionary';
import { themes } from './themes.mjs';

for (const theme of themes) {
  const sd = new StyleDictionary({
    source: ['tokens/base/**/*.json', `tokens/themes/${theme}/**/*.json`],
    log: { verbosity: 'silent' },
    platforms: {
      css: {
        transformGroup: 'css',
        buildPath: `build/${theme}/`,
        files: [{ destination: 'tokens.css', format: 'css/variables', options: { outputReferences: true } }],
      },
      json: {
        transformGroup: 'js',
        buildPath: `build/${theme}/`,
        files: [{ destination: 'tokens.json', format: 'json/flat' }],
      },
    },
  });
  await sd.buildAllPlatforms();
  console.log(`tokens: ${theme}`);
}
