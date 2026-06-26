# Evanesco

> *Evanesco* — from Latin *evanescere*, "to vanish." Also the vanishing spell from Harry Potter. Fitting for an app that makes your metadata disappear.

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-blue.svg)]()
[![Release](https://img.shields.io/github/v/release/jokwa135/Evanesco)](https://github.com/jokwa135/Evanesco/releases/latest)

Evanesco is a tiny, portable Windows app that removes metadata from files and folders.

Drop a file or folder into the window, click **Remove Metadata**, and Evanesco strips the metadata locally using its bundled ExifTool. No upload. No install. No command prompt. No admin rights. No internet connection.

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

Evanesco handles all of these. If ExifTool can strip it, Evanesco can strip it.

---

## Download

**[Download Evanesco.exe from the Releases page →](https://github.com/jokwa135/Evanesco/releases/latest)**

Single file. No installer. No dependencies. Just run it.

---

## How to use

1. Open `Evanesco.exe`
2. Drag a **file** or **folder** into the app window
3. Click **Remove Metadata**
4. Read the ExifTool output shown in the app

For folders, Evanesco processes all files recursively, including nested subfolders.

---

## ⚠️ Important warning

**Evanesco modifies files in place. There is no undo.**

The app passes `-overwrite_original` to ExifTool — no backup files are kept. **Always test on copies first** if the files are important to you.

---

## Supported file types

Evanesco delegates all metadata removal to ExifTool. It supports anything ExifTool can safely write to.

| Type | Examples |
|---|---|
| Images | JPG, PNG, TIFF, WebP, HEIC, many RAW formats |
| Videos | MP4, MOV, AVI, MKV, and others |
| Audio | MP3, WAV, FLAC, M4A, and others |
| Documents | PDF, DOCX, XLSX, PPTX, and others |

> **Note on videos:** ExifTool strips metadata tags only — it does not re-encode the video. Resolution, duration, codec, and visual quality are unchanged. Evanesco also explicitly handles MP4/MOV QuickTime date atoms (`CreateDate`, `ModifyDate`, `TrackCreateDate`, `TrackModifyDate`, `MediaCreateDate`, `MediaModifyDate`) which a plain `-all=` pass can miss.

---

## Privacy

Evanesco works entirely offline. Your files never leave your computer.

---

## Built with

- **C# / Windows Forms** — no framework install required
- **[ExifTool by Phil Harvey](https://exiftool.org/)** — the industry-standard metadata tool, bundled inside the EXE
- **.NET Framework 4.x** — ships with Windows, nothing to install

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

The build script verifies the ExifTool ZIP by SHA-256, compiles and runs the unit tests, then produces `dist\Evanesco.exe`.

Run integration tests (requires `ffmpeg.exe` on PATH for MP4 fixture creation):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\integration.ps1
```

---

## Third-party software

Evanesco bundles ExifTool by Phil Harvey. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for full attribution and license details.

---

## License

Evanesco source code is released under the [MIT License](LICENSE).
