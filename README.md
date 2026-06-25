# Evanesco

Evanesco is a tiny Windows app for removing metadata from files.

Drop one file or one folder into the window, click **Remove Metadata**, and Evanesco runs bundled ExifTool locally. No upload. No install. No command prompt needed.

![Evanesco icon](assets/Evanesco-icon.png)

## What it does

- Removes metadata from files supported by ExifTool
- Accepts one dropped file or folder at a time
- Recursively processes folders, including nested folders
- Shows ExifTool output inside the app
- Uses a single standalone `Evanesco.exe`

## Download

Download the latest `Evanesco.exe` from the GitHub Releases page.

If you are building locally, the output is:

```text
dist\Evanesco.exe
```

## How to use

1. Open `Evanesco.exe`.
2. Drag a file or folder into the app.
3. Click **Remove Metadata**.
4. Read the output shown in the app.

## Important warning

Evanesco modifies files in place.

Use copies first if the files matter. The app passes `-overwrite_original` to ExifTool, so ExifTool does not keep backup files.

## Supported files

Evanesco delegates metadata removal to ExifTool. That means it can process the file types ExifTool can safely write/strip.

Common examples include:

- Images: JPG, PNG, TIFF, WebP, HEIC, many RAW formats
- Videos: MP4, MOV, AVI, MKV, and others
- Audio: MP3, WAV, FLAC, M4A, and others
- Documents: PDF, DOCX, XLSX, PPTX, and others

Some formats may be read-only or may keep structural information that is not removable metadata. Video resolution, duration, codec, and visual quality are not changed because ExifTool does not re-encode the video.

## Privacy

Evanesco works offline. Files are processed on your computer.

## Build from source

Requirements:

- Windows
- .NET Framework 4.x compiler available at `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`
- PowerShell

Build:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

Run verification:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\integration.ps1
```

## Third-party software

Evanesco bundles ExifTool by Phil Harvey.

See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for attribution and license details.

## Maintenance

This is a small personal utility. Maintenance is best-effort.

## License

Evanesco source code is released under the MIT License. See [LICENSE](LICENSE).
