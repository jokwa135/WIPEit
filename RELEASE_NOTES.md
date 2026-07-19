# Evanesco release notes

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
