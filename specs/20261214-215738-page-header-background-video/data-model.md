# Data model: Page header background video

Every change below is to the shared schema in `src/UmbracoSample.Schema/uSync/Root`, made under `make schema` (ADR 0025), because the page header is shared by both hosts.
Nothing goes in a host's own uSync folder except fixture content and media.

## Schema changes

| Item | Kind | Change | ADR 0031 kind |
|---|---|---|---|
| `pageHeaderBlock` (element type, key `bc98684b-8a7a-41d7-8d34-9028247c3c84`) | Element type | Adds `backgroundVideo`, optional, after `image`, with help text | Addition |
| Video Media Picker (new) | Data type | Media Picker (`Umbraco.MediaPicker3`), filtered to the built-in Video media type (`umbracoMediaVideo`, key `f6c515bb-653c-4bdc-821c-987729ebe327`), single item, no crops, not required | Addition |
| Upload Video (built-in, key `70575fe7-9812-4396-bbe1-c81a76db71b5`) | Data type | `fileExtensions` becomes `["mp4"]`, from `mp4`, `webm` and `ogv` | Narrowing: if the before-merge check lists it, it gets an entry with its reason (only MP4 is accepted, ADR 0039) and what editors must do (nothing; no video could be uploaded before) |

No property is removed, renamed or reshaped, so the change ships in any release.
The multi-site host's seed content uses no page header, so `scripts/multisite-content.mjs` and the generated sample content need no change.

### `backgroundVideo`

- **Name**: Background video
- **Help text**: Shows only with a title-on-image layout and an image.
  The image is shown first, and whenever the video cannot play.
  Use a clean, landscape MP4 (H.264) of at most 4 MB, 20 seconds and 1920 × 1080, with no sound and no location metadata.
  The video plays three times and then shows the image again, so pick one that matches the image.
  It must be decorative: no words, no information a visitor needs, and no flashing.
- **Validation**: none at the field; the upload check (ADR 0039) and the render-time fallbacks enforce the rules.

### The Video media type

The built-in type is used as it is: `umbracoFile` (Upload Video), `umbracoExtension` and `umbracoBytes`.
`umbracoExtension` and `umbracoBytes` are what the page header reads at render (research R6).

## Upload settings

Both hosts' `appsettings.json`, under `Umbraco:CMS:Content`:

- `AllowedUploadedFileExtensions` gains `mp4`.
- `DisallowedUploadedFileExtensions` is unchanged.

These are host settings, not shared code, because Umbraco reads them from each host's configuration; `UploadPolicyTests` checks that the two files agree.
The video limits are not settings: they are constants in shared code (spec FR-015).

## Domain types

In `UmbracoSample.Domain`, framework-free (ADR 0009):

| Type | Shape | Rules |
|---|---|---|
| Video limits | Constants: 4,194,304 bytes, 20 seconds, 1920 × 1080 | One definition, used by the reader, the page header's render check and the help-text test |
| Inspection result | Either accepted (duration, width, height, length) or refused (one reason) | Closed: no other state can be built (ES-021) |
| Refusal reason | Too large, too long, too wide or tall, has audio, has location metadata, more than one track, not H.264, not MP4, unreadable | Fixed set; the host maps each to the editor's message |

## Component model

In `UmbracoSample.Components`:

| Type | Change |
|---|---|
| `PageHeaderModel` | Gains `Video`: the video's URL when it is usable, otherwise none |
| `PageHeaderSetAside` | Gains `Video = 8` |
| `PageHeaderModel.Create` | Keeps the video only with a title-on-image layout and a usable image; otherwise sets `Video` aside |

### States the page header can be in

| Layout | Image | Video | Renders | Set aside |
|---|---|---|---|---|
| Panel | any | picked | Panel | `Video` |
| On image | missing, or no alt text | picked | Panel (as #182) | `Layout`, `Image` as today, and `Video` |
| On image | usable | none | Title on image (as #182) | none |
| On image | usable | trashed, deleted or no file | Title on image | `Video` |
| On image | usable | not `mp4`, or over 4 MB | Title on image | `Video` |
| On image | usable | usable | Title on image with the video and control | none |

The hidden-title option works as in #182 in every row.

## Fixtures

Hand-written uSync files in the Flagship host, as for #182:

| Fixture | Content |
|---|---|
| `fixture-page-header-video` | Title on image, centred, with eyebrow, intro, link and `page-header-video.mp4` |
| `fixture-page-header-video-white` | Title on image with text, over `page-header-white.png` and `page-header-white.mp4` (the contrast check at 4.5:1) |
| `fixture-page-header-video-title-only` | Title only over the same white image and video (the check at 3:1) |
| Media | `fixture-video` and `fixture-video-white`, Video media items pointing at the seed files under `/media/fixtures/` |

The fallback cases are created by the integration tests through the back office, as `PageHeaderFallbackTests` does today.
