# Evanesco release notes

## v1.3.0

Deeper cleaning, Office document support, and an honest account of the limits.

### Features

- **H.264 bitstream SEI stripping** — removes encoder identification carried *inside* the video data, not just the container: the x264 build string, the full encode parameter list, timecode, and vendor UUIDs. A container remux never touched this
- **Office and OpenDocument support** — DOCX, XLSX, PPTX and ODT, ODS, ODP are now cleaned instead of skipped. ExifTool can read these properties but cannot write them, so Evanesco rewrites the package directly. Document content is copied through untouched
- **Three video cleaning levels** — Standard (lossless remux), Deep (re-encode, replaces the source device's compression fingerprint), Maximum (adds denoising and halves the resolution to reduce camera sensor-noise identification). Optional crop region and resolution restore
- **Clean to a copy** — writes the result alongside the original and leaves the source byte-for-byte untouched. Any option that could invalidate a file switches this on automatically
- **Verification pass** — re-reads the file after cleaning and reports what was removed, what survived, and what was deliberately left alone with the reason
- **Presets and a settings dialog** — Quick, Thorough, Maximum, or Custom on the front screen; per-layer options tucked into tabs
- **Alternate data stream removal** and optional **filename neutralisation**
- **JPEG quantization table normalisation** — camera and editor compression signatures that survive tag stripping (opt-in; re-encodes the image)
- **PDF rebuilding via bundled qpdf** — ExifTool hides PDF metadata but leaves it in the file. Rebuilding physically discards it (opt-in; outlines, attachments, and form definitions are not carried over)
- **Document content sanitisation** — optional removal of comments, speaker notes, and tracked change history (with revision-id fingerprints), each a separate opt-in. Hidden worksheets are reported by name and only removed on request, because visible sheets often reference them
- **Progress and cancellation** for long re-encodes; cancelling leaves the original untouched

### Fixed

- Rewrite now stamps make, model, and software on MP4 files. Earlier versions silently dropped all three, which left Generic mode writing only a date

### Known limitations

- HEVC encoder SEI lives in `hvcC` extradata and cannot be removed by stream copy; the Deep and Maximum levels replace it by re-encoding
- Robust and forensic watermarks, camera sensor fingerprints (PRNU), and anything visible in the picture are not removed. The documentation now says so plainly
- C2PA Content Credentials are removed along with all other metadata, so platforms relying on them to auto-label AI-generated media will not see them
- The hidden areas of cropped images in Office documents are not removed; Word stores the full original and crops only for display
- Embedded object removal and PDF form flattening are not implemented, and are absent from the UI rather than shown disabled

### Warning

Evanesco modifies files in place unless you enable Clean to a copy. Test on copies first.

## v1.2.0

Total removal (in-file + filesystem) and a metadata rewrite window.

### Features

- Removal now also clears the NTFS `Zone.Identifier` ("downloaded from" URL) and resets filesystem timestamps — not just the metadata inside the file
- New **Rewrite Metadata...** window replaces metadata with a decoy identity: Generic (fixed), Randomize (fresh each run), or Custom (your own values)
- Rewrite covers make/model, software, capture date, GPS, artist, and copyright, on both images and video/audio
- Honest documentation: Office documents (DOCX/XLSX/PPTX) are not writable by ExifTool and are listed as unsupported

### Verified

- Zone.Identifier removal + timestamp reset
- Image and video rewrite readback (date/GPS/artist), no encoder-tag leak, streams intact
- All three rewrite modes render correctly

### Warning

Evanesco modifies files in place and resets timestamps. Test on copies first.

## v1.1.0

Complete video/audio metadata removal via bundled FFmpeg.

### Features

- FFmpeg 8.1.2 now embedded alongside ExifTool — still one standalone EXE
- Videos and audio are cleaned by a lossless remux: every stream copied bit-for-bit, zero quality loss
- Strips what tag editors can't: MKV/WebM/AVI metadata, MP3 ID3, stream-level tags, chapters, GPS/telemetry data tracks, embedded cover art
- Automatic routing: images/documents → ExifTool, video/audio → FFmpeg
- Failed remuxes leave the original file untouched

### Verified

- MP4, MP3, and MKV metadata removal with streams intact
- Mixed-folder recursive removal using both tools

### Warning

Evanesco modifies files in place. Test on copies first.

## v1.0.0

Initial public release.

### Features

- Single standalone Windows EXE
- Minimal drag-and-drop UI
- Removes metadata using bundled ExifTool
- Supports one file or one folder at a time
- Recursively processes nested folders
- Shows ExifTool output in the app
- Includes explicit MP4/MOV QuickTime date cleanup

### Verified

- Single image metadata removal
- Recursive nested-folder metadata removal
- MP4 QuickTime metadata removal

### Warning

Evanesco modifies files in place. Test on copies first.
