<p align="center">
  <img src="assets/wipeit-256.png" alt="WIPEit Icon" width="112" />
</p>

<h1 align="center">WIPEit</h1>

<p align="center">
  <strong>Zero-cloud, cross-platform Rust metadata inspector, forensic cleaner, and decoy rewriter</strong>
</p>

<p align="center">
  <a href="https://www.jsxcreatives.com"><img src="assets/jsx-creatives-logo.png" alt="JSX Creatives" height="36" /></a>
</p>

<p align="center">
  <a href="https://github.com/jokwa135/WIPEit/releases/latest"><img src="https://img.shields.io/github/v/release/jokwa135/WIPEit?style=flat-square&color=111111" alt="Latest Release" /></a>
  <img src="https://img.shields.io/badge/Platform-Windows%20%7C%20macOS%20%7C%20Linux-0078D6?style=flat-square" alt="Windows, macOS, Linux" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-blue?style=flat-square" alt="MIT License" /></a>
  <a href="https://buymeacoffee.com/jokwa135"><img src="https://img.shields.io/badge/Buy_Me_a_Coffee-FFDD00?style=flat-square&logo=buymeacoffee&logoColor=black" alt="Buy Me a Coffee" /></a>
</p>

<p align="center">
  <img src="docs/screenshots/wipe.png" alt="WIPEit Main Workspace" width="760" />
</p>

Every photo you upload, document you email, and clip you export carries an invisible trail: GPS coordinates, camera serial numbers, author names, hidden spreadsheets, editing session IDs, encoder build strings, and download origin URLs.

**WIPEit** strips all of it locally in seconds—with zero uploads, zero telemetry, safe Copy mode by default, live Before/After verification diffs, and exportable audit reports. Drop a file or an entire folder, inspect its risk score, and wipe clean.

## More Views

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/screenshots/inspect.png" alt="WIPEit Deep Metadata Inspector and Before/After Diff" /><br />
      <sub>Metadata Inspector &amp; Before/After Diff</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/screenshots/wipe-light.png" alt="WIPEit Studio Light Mode" /><br />
      <sub>Studio Light Mode</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <img src="docs/screenshots/rewrite.png" alt="WIPEit Decoy Metadata Rewrite" /><br />
      <sub>Decoy Metadata Rewrite</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/screenshots/settings.png" alt="WIPEit Cleaning Engine Settings" /><br />
      <sub>Cleaning Engine Settings</sub>
    </td>
  </tr>
</table>

<p align="center">
  <img src="docs/screenshots/about.png" alt="WIPEit About Page" width="640" /><br />
  <sub>About</sub>
</p>

## Highlights

- **Deep Pre-Wipe & Post-Wipe Inspector**: Categorizes GPS, Camera, Author, Document, Media Streams, and System leaks, computes a deterministic 0–100 privacy risk score, and shows exact Before → After diffs with exportable JSON and Markdown verification reports.
- **Pure-Rust Office & OpenDocument Sanitizer**: Strips `DOCX`, `XLSX`, `PPTX`, `ODT`, `ODS`, and `ODP` metadata directly in Rust (`zip` + `quick-xml`), normalizes archive timestamps to `2000-01-01`, reports hidden/very-hidden Excel worksheets by name, and optionally removes comments, speaker notes, tracked changes + `rsid` session fingerprints, and hidden sheets (with an automatic Copy-mode safety interlock).
- **Lossless Media Remux + H.264 SEI Strip**: Cleans MP4, MOV, MKV, WebM, AVI, MP3, FLAC, WAV, and more via FFmpeg stream copy—dropping container metadata, chapters, GPS telemetry tracks, cover art, and H.264 NAL type 6 encoder SEI without touching video or audio quality.
- **3 Video Cleaning Levels**: **Standard** (lossless remux + H.264 SEI strip), **Deep** (libx264 CRF 18 + 1% punch-in + optional crop + 10-bit and HDR transfer preservation), and **Maximum** (strong `hqdn3d` denoising + half-resolution Lanczos downscale + optional single-pass resolution restore).
- **Physical PDF Rebuilding**: Pairs ExifTool metadata stripping with optional `qpdf` page-tree reconstruction so superseded PDF metadata objects are physically discarded rather than merely hidden.
- **Decoy Rewrite Mode**: Stamp a clean **Generic**, **Random**, or **Custom** identity across images and video/audio—including QuickTime `keys` atoms (`-movflags use_metadata_tags`) so MP4/MOV make, model, and software fields stick.
- **Filesystem Scrubbing**: Neutralizes file timestamps to `2000-01-01` cross-platform, removes Windows NTFS `Zone.Identifier` (and optionally all alternate data streams), and optionally randomizes identifying filenames.
- **Safe Mode + Parallel Batch Queue + CLI**: Defaults to non-destructive **Copy** mode (`name.cleaned.ext`), processes nested folders concurrently with instant cancel, and ships a full headless CLI (`wipeit --cli ...`) for scripts and automation.

## ISLEit Integration

When [ISLEit](https://github.com/jokwa135/isleit) is running on Windows, WIPEit connects automatically over local loopback JSON-RPC (`127.0.0.1`) with a 250 ms non-blocking timeout:

- Registers itself as a live plugin (`%LOCALAPPDATA%\ISLEit\plugins\wipeit.json`) on startup.
- Streams real-time batch progress cards (`isleit.pushWidget` + `isleit.activityUpdate`) to the island while wiping files.
- Pops a completion toast (`12 files · 84 tags removed`) when a batch finishes and clears its card automatically when idle or closed.

## Honest Limits

A privacy tool should tell you what it **cannot** remove:

- **Robust / forensic watermarks** (Digimarc, NexGuard, Cinavia) live in perceptual media coefficients designed to survive re-encoding, cropping, and scaling. No level of WIPEit removes them.
- **Camera sensor fingerprint (PRNU)** is untouched in Standard and Deep; Maximum attenuates it via denoising and downscaling but does not guarantee erasure.
- **Visible content** (burned-in timestamps, faces, watermarks, on-screen text) stays unless explicitly removed with a Crop region.
- **HEVC bitstream SEI** sits in `hvcC` extradata and cannot be stripped by stream copy. Standard leaves it on HEVC files (including default iPhone recordings); use Deep or Maximum to re-encode and replace it.
- **C2PA Content Credentials** are stripped along with other metadata. If you clean synthetic media, disclose it separately where required.
- **PDF outlines, attachments, and AcroForm definitions** are not carried across when **Rebuild PDF** is enabled, which is why physical PDF rebuild is opt-in.
- **Cropped image data inside Office documents** (hidden areas outside Word's display crop) is not re-encoded or discarded.

## Download & Install

Grab the latest release from [GitHub Releases](https://github.com/jokwa135/WIPEit/releases/latest):

- **Windows (x64)**: Run `WIPEit-Setup-2.0.1-x64.exe` (bundles ExifTool, FFmpeg/FFprobe, and qpdf—zero extra installs) or extract `wipeit-2.0.1-win-x64.zip`.
- **macOS**: Install `WIPEit_2.0.1_*.dmg` (install `exiftool`, `ffmpeg`, `qpdf` via Homebrew for full format coverage).
- **Linux**: Install the `.deb` or `.AppImage` package (install `exiftool`, `ffmpeg`, `qpdf` from your system package manager).

### CLI Usage

```powershell
# Inspect metadata & privacy risk score without modifying files
wipeit --cli --inspect photo.jpg

# Wipe a folder safely to copies with the Thorough preset and export a Markdown report
wipeit --cli ./exports --preset thorough --copy --report verification.md
```

## Building & Testing

```powershell
npm ci
npm run build:web
cargo test --jobs 4
cargo clippy --all-targets --jobs 4 -- -D warnings
cargo build --release -p wipeit --features custom-protocol --jobs 4
```

Build the Windows installer and portable ZIP (requires Inno Setup 6):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\installer\build-win-dist.ps1 -Version 2.0.1
```

## License

WIPEit source code is released under the [MIT License](LICENSE). See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for GoldmanUI, ExifTool, FFmpeg, and qpdf license notices.

## Support

WIPEit is free and open-source, built by [JSX Creatives](https://www.jsxcreatives.com). If it helped protect your privacy, you can support development on [Buy Me a Coffee](https://buymeacoffee.com/jokwa135).
