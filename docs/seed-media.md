# Seed media

uSync carries media items, their alt text and the path of their file, but not the files themselves.
Seed media puts real files at those paths, so imported content shows real images.
Fixture images (`SeedMedia/fixtures/`) seed locally and in CI only; the sample site's images and downloads (`SeedMedia/sample/`) ship in the image and seed on dev as well ([sample-site.md](sample-site.md)).

## The images

`scripts/seed-images.mjs` draws the PNGs from the themes' colour tokens ([themes.md](themes.md)) and supplies the JPEG fixture as bytes:

- **The sample site's images** use the spruce theme's colours (`frontend/tokens/themes/spruce/color.json`), as the site does:
  - heroes are layered compositions on spruce, with a deep disc, a brass ring, a dot grid and a copper wave across the foot;
  - cards take turns between rising lines on sand, discs and a bar on deep spruce, and rings over a spruce band on paper;
  - portraits are geometric tiles of four quarter discs;
  - awards are scalloped badges with a ring and a star.
- **The fixtures' images** keep their circles and bars in the plain theme's colours (`frontend/tokens/themes/plain/color.json`). They are unchanged, so the tests that read their alt text and files stay as they were.
- **The white photograph** (`fixtures/page-header-white.png`, 1600 by 900) is the plain theme's background, white, all over: the lightest photograph there is, under the page header's text, so the end-to-end contrast check reads the overlay at its weakest ([page-header.md](components/page-header.md)).
- **The JPEG photograph** (`fixtures/photograph.jpg`, 800 by 450, 5,388 bytes) is the one JPEG: a synthetic drawing of a dark disc and a white rectangle on a blue gradient, not in the theme colours. Node cannot encode JPEG without a package, so the script holds its bytes as base64 rather than drawing it. It is the fixture for the WebP picture ([image.md](components/image.md#webp)), on `/fixture-image-jpeg/`.

They hold no people, faces, logos or text.
The script writes PNG with Node's own `zlib`, so it adds no dependency, and it is deterministic: the same name always gives the same picture, meaning the same header and the same pixels.
It does not always give the same bytes.
How zlib compresses the pixels depends on the zlib that Node uses: the official Node builds bundle their own, and some builds, such as Homebrew's, use the operating system's zlib, which compresses the same pixels into different bytes.
The tests therefore compare drawn PNGs by their chunks, header and pixels and compare the JPEG byte for byte, and the script leaves a committed image alone when it already shows the picture the script draws, so running it on another Node build changes no file.
Run it after changing the list of images or the colours:

```sh
node scripts/seed-images.mjs
```

The images are committed under `src/UmbracoSample.Flagship/SeedMedia/`, at the path under the media root that their uSync media item names (`/media/fixtures/hero-with-alt.png` is `SeedMedia/fixtures/hero-with-alt.png`).

The sample site's images live under a version folder, `sample/v2/` today (`SAMPLE_VERSION` in the script).
The seeder never overwrites a file, so an environment that already holds an image (dev's Blob storage) would keep showing the old drawing at the old path.
A redraw therefore bumps the version.
The script then deletes the earlier files from the repository, and `scripts/sample-content.mjs` points each media item at the new path.
A media item keeps its key, which comes from the image's stable name (`sample/hero-home.png`), so content that uses it is unchanged.
On dev, uSync's import at startup (`ImportAtStartup` is `All`) updates the changed media items, and the seeder writes the new files.
The old files stay in dev's Blob storage, unreferenced; nothing deletes them.
Each image media item also records its pixel size (`umbracoWidth`, `umbracoHeight`), as an upload would; `scripts/test/media-dimensions.test.mjs` checks that it matches the file.
It reads the size with `imageSize` in `scripts/media-item.mjs`, the reader the multi-site generator's `imageItem` uses too ([multi-site.md](multi-site.md)).
It reads PNG (the `IHDR` chunk) and JPEG: it skips any `FF` fill bytes before a marker, walks the segments by their stated length to the first baseline (SOF0) or progressive (SOF2) frame header and reads the size there, ignoring EXIF rotation.
Any other format or frame type, a segment length under 2, a segment past the end of the file, or a file cut short fails with an error that names the file; it never guesses a size.
`scripts/test/seed-images.test.mjs` checks that the committed images show exactly what the script draws, with a message that names every image that differs and whether its chunks, its header or its pixels do, that the downloads and the JPEG are exactly the bytes the script makes (they hold no data that a zlib build could compress differently), and that the JPEG reads as 800 by 450; it also checks that every image a media item names is seeded and none is extra, that the colours come from the tokens (fixtures from plain, the sample site from spruce), that the sample images sit under the current version with no older file left behind, and that the total stays under 300 KB.

Seed images use PNG or JPEG. ImageSharp crops and resizes both formats. ADR 0008 documents the SVG upload restriction.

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
