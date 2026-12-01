# Seed media

uSync carries media items, their alt text and the path of their file, but not the files themselves.
Seed media puts real files at those paths, so imported content shows real images.
Fixture images (`SeedMedia/fixtures/`) seed locally and in CI only; the sample site's images and downloads (`SeedMedia/sample/`) ship in the image and seed on dev as well ([sample-site.md](sample-site.md)).

## The images

`scripts/seed-images.mjs` draws them: abstract circles and bars in the plain theme's colours (`frontend/tokens/themes/plain/color.json`, [themes.md](themes.md)), on the surface colour.
They hold no people, no logos and no text.
The script writes PNG with Node's own `zlib`, so it adds no dependency, and it is deterministic: the same name always gives the same bytes.
Run it after changing the list of images or the colours:

```sh
node scripts/seed-images.mjs
```

The images are committed under `src/UmbracoSample.Flagship/SeedMedia/`, at the path under the media root that their uSync media item names (`/media/fixtures/hero-with-alt.png` is `SeedMedia/fixtures/hero-with-alt.png`).
Each image media item also records its pixel size (`umbracoWidth`, `umbracoHeight`), as an upload would; `scripts/test/media-dimensions.test.mjs` checks that it matches the file.
`scripts/test/seed-images.test.mjs` checks that the committed files are exactly what the script draws, that every image a media item names is seeded and none is extra, that the colours come from the tokens, and that the total stays under 300 KB.

They are PNG, not SVG: uploads of SVG to `/media` are refused (ADR 0008), and the image pipeline (ImageSharp) crops and resizes PNG.

## The seeder

`MediaSeeder` runs once Umbraco has started.
It writes each seed file into Umbraco's media file system, local disk or Blob storage alike, when the file is missing there.
Hidden files, dotfiles and links are skipped.

- It runs only where uSync imports content: `uSync:Settings:FirstBootGroup` or `ImportAtStartup` is `All` (Development, CI and the dev stack). Production imports settings only, so it never runs there.
- It never overwrites a file, so an image an editor replaced stays.
- It refuses any path that is not a plain relative path under the media root: lower-case letters, digits, `-`, `_` and `.` in each segment, no empty, `.` or `..` segment.

Fixture images (`SeedMedia/fixtures/`) are kept out of the published image, like fixture content.
`MediaSeederTests` covers the switch against the real `appsettings.json`, the path rule, and that seeding twice writes nothing the second time.
`SiteFilesTests` checks through the real stack that a seeded image is served, that the image pipeline resizes it, and that a page renders it with its media item's alt text.
