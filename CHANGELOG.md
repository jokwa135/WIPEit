# Changelog

All notable changes to Evanesco are documented here.

## [1.3.0] — 2026-07-27

### Added

- **Clean to a copy.** Optional mode that writes the cleaned result alongside the original and leaves the source byte-for-byte untouched, removing the "no undo" risk. Destination names avoid collisions (`file.cleaned.ext`, then `.cleaned-2`), and folders are mirrored to `<name>-cleaned`. Any option capable of invalidating a file switches this on automatically and cannot be silently overridden
- **Office and OpenDocument support.** DOCX, XLSX, PPTX (and their macro/template variants) plus ODT, ODS, ODP are now cleaned rather than skipped. ExifTool can read these properties but cannot write them, so Evanesco rewrites the package directly: `docProps/core.xml`, `app.xml`, and `custom.xml` are replaced with empty equivalents, and per-entry ZIP timestamps — which record when the document was last edited — are normalised. Document content is copied through untouched
- **Presets and a settings dialog.** The main window now offers *Quick* (metadata only, lossless — the previous default), *Thorough*, *Maximum*, and *Custom*, with per-layer options moved into a tabbed Settings dialog covering Video, Images, Documents, and Filesystem. The front door stays a drop zone and two buttons; depth is one click away rather than crowded onto one screen. No preset enables anything capable of invalidating a file
- **Alternate data stream removal.** Beyond `Zone.Identifier`, NTFS files can carry arbitrary named streams from editors, sync tools, and taggers, and these travel with the file on an NTFS-to-NTFS copy. All of them can now be enumerated and cleared. The unnamed default stream, which holds the file's actual contents, is never touched
- **Filename neutralisation.** Optional replacement of the filename with a random token, keeping the extension. `IMG_4021.jpg` names a camera convention and `Q3_Budget_JSmith_FINAL.xlsx` names a person; neither is metadata, and both leak. The replacement is random rather than sequential so a batch does not disclose its own ordering
- **JPEG quantization table normalisation.** Cameras and editors use characteristic compression tables that survive tag stripping because they are part of the compression structure, not the metadata. Opt-in, since replacing them means re-encoding the image
- **Document content sanitisation.** Optional removal of the things that leak as badly as metadata but are not metadata: **comments** (the comment parts, their inline anchors, relationship entries, and content-type overrides all go together, so the document still opens), **speaker notes** in PowerPoint, and **accepting tracked changes** — insertions are unwrapped, deletions discarded, revision records and `rsid` editing-session fingerprints cleared. Each is a separate opt-in; nothing is sanitised implicitly
- **Hidden worksheet handling.** Hidden and very-hidden sheets are **reported by name** by default and never touched, because visible sheets frequently reference them. Removing them is a separate opt-in that trips the copy-mode interlock
- **PDF rebuilding via bundled qpdf 12.3.2.** ExifTool edits PDFs incrementally, so metadata was removed from view while the superseded objects stayed in the file — verified on a real PDF, where the creator string survived three times in the bytes after an `-all=` pass. Enabling **Rebuild PDFs** follows up with `qpdf --empty --pages`, which reconstructs the document from its page tree and physically discards the old objects. Opt-in, because outlines, attachments, and form definitions do not survive the rebuild; the *Thorough* and *Maximum* presets enable it
- **Verification pass.** After cleaning, the file is re-read and the result reported: what was removed, what survived, and what was deliberately left alone with the reason. Known limitations surface at the moment they apply — an HEVC file cleaned at Standard now says so, and points at the levels that would fix it, instead of leaving it to the README

### Added

- **Video cleaning levels.** A new selector chooses how hard Evanesco works on video:
  - *Standard* — the existing lossless remux. No quality loss, unchanged behaviour, still the default
  - *Deep* — decodes and re-encodes (H.264, CRF 18) with a 1% punch-in. Normalizes the encoder fingerprint so the compression signature no longer identifies the source device, and destroys naive pixel steganography. Costs one compression generation
  - *Maximum* — adds strong denoising and halves the resolution (floored at 240p). Reduces camera sensor-noise (PRNU) correlation at a visible cost to image quality
- **Restore original resolution** (Maximum only): scales back up to the source frame size within the same filter chain. The downscale has already discarded the detail, so nothing removed returns — but the clip regains its original dimensions using lanczos rather than whatever the player or upload platform would apply, and because it happens in one pass it costs no second compression generation. Useful where a platform allocates upload bitrate by resolution. With a crop set, it restores the post-crop size so the picture is not stretched
- **Crop region** for the re-encode levels, with presets for the usual burned-in offenders (bottom subtitle band, top timestamp strip) plus manual pixel entry. Regions are clamped to the real frame; an origin outside the frame is ignored rather than relocated
- **Progress and cancellation** for long re-encodes: a live progress bar driven by ffmpeg's `-progress` output, and a Cancel button. Cancelling kills ffmpeg, removes the temp file, and leaves the original untouched
- Re-encoded output preserves 10-bit sources rather than flattening them to 8-bit, and carries HDR transfer characteristics through when present
- **H.264 SEI stripping:** the remux now discards NAL unit type 6 from H.264 streams, removing encoder identification carried *inside* the bitstream rather than in the container — the x264 build string, the full encode parameter list, timecode, and vendor UUIDs. Container remuxing never touched this data
- Bundled `ffprobe.exe` from the same FFmpeg 8.1.2 build, used to identify the video codec before choosing bitstream filters

### Fixed

- **Rewrite now stamps make/model/software on MP4.** Previously these three fields were silently dropped by the MP4 muxer (documented in 1.2.0 as an MKV/images-only capability), which left *Generic* mode writing only a date. Adding `-movflags use_metadata_tags` routes them into the QuickTime `keys` atom — the same one Apple uses for `com.apple.quicktime.make`

### Fixed

- **Extracted tool runtimes are now deleted instead of accumulating forever.** Each launch unpacks roughly 230 MB of bundled tools to a temporary folder, and on the next launch the previous one was *moved* to a retirement folder that nothing ever emptied. Every launch therefore leaked its full extraction permanently — a real machine had 4.9 GB across 31 abandoned directories. Startup now purges the retirement folder, which is the safe moment to do it since nothing from an earlier run still holds the files. The purge is scoped to directories this code created, so a misconfigured `EVANESCO_FORDELETION_ROOT` cannot take unrelated files with it. Verified: a single launch reclaimed 4.42 GB

### Fixed (UI)

- The window title kept the last reported percentage after a run finished, so it sat on "99%" indefinitely. Two causes, both fixed: the title is now reset when a run ends, and ffmpeg's closing `progress=end` line is treated as completion instead of being ignored, so the bar actually reaches 100
- The title bar showed the stock WinForms icon. `/win32icon` only sets the icon Explorer and the taskbar use; the form's own `Icon` property was never assigned. The application icon is now embedded as a resource and applied to the window
- The "Video level" label was truncated to "Video" at its 72px width
- The crop control was unexplained: it greyed out for two unrelated reasons (no file selected, or a level that does not re-encode) that looked identical, and signalled a configured region with a bare asterisk. It now sits on its own row with a status line stating either why it is unavailable or the exact region in use, plus a tooltip
- The "Restore original resolution" checkbox painted as a solid dark square under a dark Windows theme, reading as already ticked. It now uses the system renderer

### Not implemented

- **Hidden areas of cropped images** in Office documents. Word stores the whole original image and crops it only for display; replacing it with the visibly cropped version needs image decoding and re-encoding. Absent from the settings dialog rather than shown disabled
- **Embedded object removal** and **PDF form flattening**. Same treatment: absent rather than inert
- **Outlines, attachments, and form definitions in rebuilt PDFs.** The rebuild constructs a new document from the page tree, so structures outside it are lost. Preserving them would need a more selective rewrite than `--empty --pages`

### Known limitations

- **HEVC bitstream SEI is not removed.** In HEVC the encoder SEI lives in `hvcC` extradata rather than the packet stream, and no stream-copy path reaches it — verified against `filter_units` (types 39, 39-40, 39|40), `hevc_metadata`, and an Annex B round-trip. Only a re-encode clears it. This matters because iPhones record HEVC by default

### Changed

- EXE grows to ~85 MB (from ~48 MB) due to the added `ffprobe.exe` and `qpdf`
- **Store packaging moved from MSI to MSIX.** The Store re-signs MSIX packages with a Microsoft certificate during certification, so no code-signing certificate is needed. MSI and EXE submissions are not re-signed and would have required a purchased certificate. `release.ps1` now builds an unsigned MSIX with `MakeAppx.exe`, and the WiX installer project has been retired

### Verified

- H.264 SEI removal: 667 trace entries reduced to 0, with the source payload confirmed to contain the full x264 build and parameter string
- HEVC passthrough unaffected: 60/60 frames, clean decode, no bitstream filter applied
- Rewrite readback on MP4: make/model/software present in the `Keys` atom, no source metadata leakage, SEI cleared
- FFprobe codec identification against H.264, HEVC, MP3, and FLAC inputs, plus the missing-file error path
- Deep and Maximum levels end-to-end on 720p and 1080p sources: filter chain, re-encode, resolution change (1280x720 to 634x356 at Maximum), 0 SEI bytes in output, no source metadata carried over, clean decode
- Progress streaming (6 reports reaching 99% on a 20-second clip) and cancellation (original left byte-identical, no temp file stranded)
- Restore original resolution: a 1920x1080 source returns as 1920x1080 through a 534p intermediate in a single encode, with 0 SEI bytes in the output
- Copy mode against real media and a real Word document: source SHA-256 identical before and after, cleaned copy produced alongside
- Office cleaning against a genuine Word file: `Creator`, `LastModifiedBy`, `Template`, `RevisionNumber`, edit time and both dates removed; ZIP integrity intact, all 12 entries retained, and `word/document.xml` byte-identical to the source
- Verification report on an HEVC file: correctly reports the hvcC SEI gap with the levels that resolve it, alongside PRNU and watermark limits
- PDF rebuilding on a real PDF: creator string present three times in the raw bytes after an ExifTool pass, zero after the rebuild, page count preserved
- Comment removal on a genuine Word document: comment parts, authors, anchors, relationships and content-type overrides all removed; body text, styles, theme, and custom XML retained; exactly one package part removed and every remaining part still parses
- Speaker notes, tracked-change acceptance, and hidden-worksheet handling against constructed packages, each asserting the document survives and unrelated parts are untouched

### Not verified

- HDR passthrough on the re-encode levels. The code carries `color_trc`/`color_primaries` through, but no HDR-tagged sample was available to test against — synthetic clips did not retain the tags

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
