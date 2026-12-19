# Quickstart: checking the page header background video

The automated tests cover the contract (`contracts/page-header-video.md`).
This guide is for the checks they cannot make: a real phone, a real screen reader, and the editor's view of an upload.

## Prerequisites

- A local stack with the seed content: `make run` (with `ISOLATED=1` beside another checkout's stack).
- A fresh local database if you have edited content in the back office, so the fixtures are as seeded.

## Automated checks

| Command | What it proves for this feature |
|---|---|
| `make validate` | The reader's example, property and corpus tests; the upload policy; the policy builder; the component contract tests; the seed video script's output |
| `make test-integration` | Uploads through the Management API, refusals and their messages, the video's headers and byte ranges, the policy against every reference on the fixtures, and the fallback warnings |
| `make e2e` | Playback, pause and play by keyboard and pointer, three plays then the image, reduced motion, save-data, no script, contrast over a white video, axe while playing and paused, and the visual baselines |
| `make lighthouse` | The image is the largest contentful paint, the video's bytes stay within 4 MB, and every other budget holds |

## Manual checks

1. **Safari on an iPhone** (no automated browser covers it).
   Open `/fixture-page-header-video/` on the phone over the local network or on dev.
   Expected: the image shows, then the video plays inside the banner, never full screen, with no browser controls; it stops after three plays and the image returns.
2. **Low Power Mode on the iPhone.**
   Expected: Safari refuses autoplay, the image stays, and the control offers to play; tapping it plays the video.
3. **Screen reader**, as in `docs/accessibility-manual-check.md`, on `/fixture-page-header-video/`.
   Expected: the video is never announced; the control comes after the banner's text and link; its name says it pauses the background video, and after pressing it, that it plays it.
   Record the run as that document says.
4. **The editor's upload**, in the back office.
   Upload `fixtures/page-header-video.mp4` from `src/UmbracoSample.Flagship/SeedMedia` to the media library: it is accepted.
   Upload one of the `invalid-*` files from the reader's corpus: it is refused with the limit named, and no file appears under `/media`.
   Open a page header: the Background video field shows its help text, and picking a video shows it in preview.
