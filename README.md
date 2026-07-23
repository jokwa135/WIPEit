# Evanesco

> *Evanesco* — from Latin *evanescere*, "to vanish." Also the vanishing spell from Harry Potter. Fitting for an app that makes your metadata disappear.

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-blue.svg)]()
[![Release](https://img.shields.io/github/v/release/jokwa135/Evanesco)](https://github.com/jokwa135/Evanesco/releases/latest)

Evanesco is a tiny, portable Windows app that removes metadata from files and folders.

Drop a file or folder into the window, click **Remove Metadata**, and Evanesco strips the metadata locally using its bundled ExifTool and FFmpeg. No upload. No install. No command prompt. No admin rights. No internet connection.

![Evanesco icon](assets/Evanesco-icon.png)

---

## Why you might want this

Metadata is invisible information embedded inside your files. Photos store GPS coordinates, camera model, lens settings, and timestamps. Documents store author names, revision history, and software version. Videos store device identifiers and creation dates.

**You might want Evanesco if you:**

- Share photos online and don't want the exact GPS location of your home embedded in them
- Send documents to others and don't want your name, machine name, or edit history exposed
- Post videos and don't want device or creation metadata attached
- Work with sensitive files and want a clean, metadata-free copy before sharing
- Are a journalist, researcher, or activist who needs to remove identifying information from files
- Just want clean files — no data trail, no fingerprints

Evanesco handles all of these. Images and documents are cleaned by ExifTool; videos and audio are cleaned by a lossless FFmpeg remux — including formats ExifTool cannot write at all (MKV, WebM, AVI) and stream-level metadata a tag editor can never reach.

---

## Download

**[Download Evanesco.exe from the Releases page →](https://github.com/jokwa135/Evanesco/releases/latest)**

Single file. No installer. No dependencies. Just run it.

---

## How to use

1. Open `Evanesco.exe`
2. Drag a **file** or **folder** into the app window
3. Click **Remove Metadata** to erase everything, or **Rewrite Metadata...** to replace it with a chosen identity
4. Read the output shown in the app

For folders, Evanesco processes all files recursively, including nested subfolders.

### What "Remove Metadata" clears

Every removal is total — it strips metadata both **inside** the file and **beside** it in Windows:

- **In-file metadata** — EXIF/GPS/XMP/IPTC in images, and all container/stream metadata, chapters, telemetry tracks, and cover art in video/audio.
- **`Zone.Identifier`** — the hidden NTFS "downloaded from the internet" stream that records the source URL of downloaded files.
- **Filesystem timestamps** — the NTFS created/modified/accessed times are reset to a neutral value (2000-01-01), so the dates don't leak into archives or on shared media.

### Rewrite Metadata (decoy identity)

Instead of leaving a conspicuously blank file, you can strip everything and stamp new values. **Rewrite Metadata...** opens a window with three modes:

- **Generic** — writes the same fixed, plausible decoy every time (a common phone, a neutral date, no GPS).
- **Randomize** — generates fresh plausible values on each run (random camera, date, and GPS near a real city).
- **Custom** — you type exact values for make/model, software, capture date, GPS, artist, and copyright.

Rewrite works on images (via ExifTool) and video/audio (via FFmpeg). Note: MP4/MOV keep standard fields like date, GPS, artist, and copyright, but not arbitrary make/model tags — those are kept on formats like MKV that allow free-form tags, and on all images.

---

## ⚠️ Important warning

**Evanesco modifies files in place. There is no undo.**

No backup files are kept, and filesystem timestamps are reset. **Always test on copies first** if the files are important to you.

---

## Supported file types

Evanesco routes each file to the right tool automatically:

| Type | Examples | Cleaned by |
|---|---|---|
| Images | JPG, PNG, TIFF, WebP, HEIC, many RAW formats | ExifTool |
| Videos | MP4, M4V, MOV, MKV, WebM, AVI, WMV, FLV, MPG, TS, 3GP | FFmpeg remux |
| Audio | MP3, M4A, FLAC, WAV, OGG, OPUS, WMA, AIFF, AAC, MKA | FFmpeg remux |
| Documents | PDF | ExifTool |

> **Note on videos and audio:** tag editors like ExifTool cannot fully clean many video containers (MKV, WebM, and AVI are read-only for it, and stream-level metadata survives a tag pass everywhere else). Evanesco instead rebuilds the container with its bundled FFmpeg: every video, audio, and subtitle stream is **copied bit-for-bit — no re-encoding, zero quality loss** — while all metadata, chapters, embedded telemetry/data tracks (e.g. GoPro GPS), attachments, and embedded cover art are dropped. Resolution, duration, codec, and quality are unchanged.
>
> **Note on documents:** ExifTool edits PDFs incrementally, so a PDF's old metadata is hidden from viewers but not physically shredded from the file. Office formats (DOCX, XLSX, PPTX) are **not** currently supported — ExifTool can read their author/company/history but cannot write to them, so Evanesco reports them as skipped rather than silently leaving metadata in place.

---

## Privacy

Evanesco works entirely offline. Your files never leave your computer.

---

## Built with

- **C# / Windows Forms** — no framework install required
- **[ExifTool by Phil Harvey](https://exiftool.org/)** — the industry-standard metadata tool, bundled inside the EXE
- **[FFmpeg](https://ffmpeg.org/)** — bundled inside the EXE for lossless video/audio metadata removal (essentials build by [gyan.dev](https://www.gyan.dev/ffmpeg/builds/))
- **.NET Framework 4.x** — ships with Windows, nothing to install

---

## Contributors

- **OpenAI Codex** — development of the original public release

---

## Build from source

Requirements:

- Windows 10 or 11 (x64)
- PowerShell (built into Windows)
- `.NET Framework 4.x` compiler at `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` (built into Windows)

Build:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

The build script verifies the ExifTool and FFmpeg vendor ZIPs by SHA-256, compiles and runs the unit tests, then produces `dist\Evanesco.exe`.

Build the Microsoft Store MSI:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\release.ps1
```

This produces `dist\Evanesco-1.2.0-x64.msi`. Store releases must be
Authenticode-signed before submission.

Run integration tests (uses the bundled FFmpeg for fixtures — nothing needed on PATH):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\integration.ps1
```

---

## Third-party software

Evanesco bundles ExifTool by Phil Harvey and FFmpeg. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for full attribution and license details.

---

## License

Evanesco source code is released under the [MIT License](LICENSE).
