# Changelog

All notable changes to Evanesco are documented here.

## [1.2.0] — 2026-07-20

### Added

- **Filesystem-level scrub (always on):** every removal now also deletes the NTFS `Zone.Identifier` "downloaded from" stream and resets the file's created/modified/accessed timestamps to a neutral value (2000-01-01) — closing the metadata that lives beside a file rather than inside it
- **Rewrite Metadata window:** strip everything, then stamp a chosen identity. Three modes:
  - *Generic* — a fixed, plausible decoy written the same way every time
  - *Randomize* — fresh plausible values each run (random camera, date, and GPS near a real city)
  - *Custom* — user-entered make/model, software, capture date, GPS, artist, copyright
- Rewrite applies to images (ExifTool) and video/audio (FFmpeg); MP4 keeps date/GPS/artist/copyright, free-form make/model are kept on MKV and all images

### Fixed

- Corrected README: Office documents (DOCX/XLSX/PPTX) are not writable by ExifTool and are now honestly listed as unsupported rather than claimed as cleaned

### Verified

- Zone.Identifier removal and timestamp neutralization (integration)
- Image rewrite stamps make/model/date/GPS/artist (readback)
- Video rewrite stamps date/artist/GPS with no encoder-tag leak and stream intact (readback)
- All three rewrite-window modes render correctly (Generic/Randomize/Custom)

## [1.1.0] — 2026-07-20

### Added

- Bundled FFmpeg 8.1.2 (essentials build, gyan.dev) embedded inside the EXE alongside ExifTool
- Video and audio files are now cleaned by a lossless FFmpeg remux (`-map_metadata -1 -c copy` with bitexact muxing): all container and stream metadata, chapters, data/telemetry tracks, attachments, and embedded cover art are removed with zero quality loss
- Full metadata removal for formats ExifTool cannot write: MKV, WebM, AVI, MP3 (ID3), and more
- Automatic per-file routing — video/audio extensions go to FFmpeg, everything else to ExifTool (folders combine both, recursively)
- FFmpeg writes to a temp file and only replaces the original on success; a failed remux leaves the original untouched

### Changed

- Integration tests use the bundled FFmpeg — no PATH dependency
- EXE grows to ~48 MB due to the embedded FFmpeg build

### Verified

- MP4 metadata removal with stream intact (width/codec preserved)
- MP3 ID3 removal with stream intact (duration preserved)
- MKV title/creation-time/encoder tag removal with stream intact
- Mixed folder (JPG + MP4) recursive removal via both tools

## [1.0.0] — 2026-06-26

Initial public release.

### Added

- Single standalone `Evanesco.exe` — no install, no dependencies, no admin rights required
- Drag-and-drop UI for one file or one folder at a time
- Recursive folder processing, including nested subfolders
- Metadata removal via bundled ExifTool 13.59 (64-bit)
- Explicit MP4/MOV QuickTime date atom removal (`CreateDate`, `ModifyDate`, `TrackCreateDate`, `TrackModifyDate`, `MediaCreateDate`, `MediaModifyDate`)
- ExifTool output displayed live inside the app
- Entirely offline — files never leave the local machine
- Embedded ExifTool ZIP extracted to a private temp directory and cleaned up on exit
- Stale runtime cleanup on startup
- Single-instance mutex (only one copy of the app runs at a time)

### Verified

- Single image (JPEG) metadata removal
- Recursive nested-folder metadata removal
- MP4 QuickTime date removal
