# Changelog

All notable changes to Evanesco are documented here.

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
