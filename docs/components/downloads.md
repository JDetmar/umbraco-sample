# Downloads

A list of files to download, each with its name, file type and size.
Element type `downloadsBlock`, view `Views/Partials/Components/Downloads.cshtml`, model `DownloadsModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | Yes | Rendered as `h2` |
| Files | `files` | Media picker of `File` media, 1 to 20 (`Download files`) | Yes | Uploaded through the Umbraco media library |

Each file renders as a link named after its media item, followed by its type and size in brackets, such as "(PDF, 1.5 MB)".
The type is the media item's extension in capitals; the size comes from `umbracoBytes` and reads in binary units with one decimal place (`FileSize.Format`).
Type and size sit outside the link, so the link's name is the file's name.
There are no icons, so nothing loads from another host.
The URL goes through `LinkModel`, so a media item whose URL is not a usable path is left out with a warning.

**Not rendered when** the heading is empty or no file has a usable URL.

**Fixtures:** synthetic `File` media items (`uSync/v17/Media/fixture-file-*`, not in the image) point at files that do not exist, as the fixture images do. The minimal fixture lists one; the maximal fixture lists three sizes: bytes, kilobytes and megabytes.
