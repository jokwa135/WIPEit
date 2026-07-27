# Third-party notices

## ExifTool

Evanesco bundles ExifTool by Phil Harvey.

- Website: https://exiftool.org/
- Source: https://github.com/exiftool/exiftool

ExifTool is not written by Evanesco's author. ExifTool remains under its upstream license terms.

The bundled Windows package includes its own license files, including:

- `exiftool_files/LICENSE`
- `exiftool_files/Licenses_Strawberry_Perl.zip`

Those files are preserved inside the embedded ExifTool package used by Evanesco.

## How Evanesco uses ExifTool

Evanesco extracts the bundled ExifTool package to a temporary runtime folder and executes ExifTool locally with arguments equivalent to:

```cmd
exiftool -api LargeFileSupport=1 -all= -QuickTime:CreateDate= -QuickTime:ModifyDate= -TrackCreateDate= -TrackModifyDate= -MediaCreateDate= -MediaModifyDate= -overwrite_original -r "folder-or-file"
```

The `-r` flag is used only for folders. Video and audio container formats are excluded from the ExifTool pass (via `--ext`) and handled by FFmpeg instead.

## FFmpeg

Evanesco bundles a Windows build of FFmpeg (essentials build by gyan.dev).

- Website: https://ffmpeg.org/
- Source: https://ffmpeg.org/download.html#get-sources
- Windows build: https://www.gyan.dev/ffmpeg/builds/

The bundled package contains two executables from that build, `ffmpeg.exe` and `ffprobe.exe`.

FFmpeg is a trademark of Fabrice Bellard, originator of the FFmpeg project. FFmpeg is not written by Evanesco's author and remains under its upstream license terms (the bundled build is licensed under the GNU General Public License version 3; the full license text is included as `LICENSE.txt` inside the embedded FFmpeg package). Evanesco invokes `ffmpeg.exe` and `ffprobe.exe` as separate external processes and is not linked against FFmpeg libraries. FFmpeg source code corresponding to the bundled build is available from the build provider and from ffmpeg.org at the links above.

## How Evanesco uses FFprobe

Before cleaning a file that can carry video, Evanesco asks FFprobe for the first video stream's codec. The answer decides whether a bitstream filter is safe to apply:

```cmd
ffprobe -v error -select_streams v:0 -show_entries stream=codec_name -of default=noprint_wrappers=1:nokey=1 "input"
```

## How Evanesco uses FFmpeg

For video and audio files, Evanesco performs a lossless remux that copies every real video/audio/subtitle stream untouched while dropping all metadata, chapters, data streams (e.g. GPS telemetry tracks), and attachments:

```cmd
ffmpeg -hide_banner -nostdin -loglevel error -y -i "input" -map 0:V? -map 0:a? -map 0:s? -map_metadata -1 -map_chapters -1 -c copy -bsf:v filter_units=remove_types=6 -fflags +bitexact -flags:v +bitexact -flags:a +bitexact "output"
```

Because `-c copy` never re-encodes, audio and video quality is bit-for-bit identical to the original.

The `-bsf:v filter_units=remove_types=6` bitstream filter is added only when FFprobe reports H.264. It discards NAL unit type 6 (SEI), which carries encoder identification such as the x264 build string and full encode parameter list. The filter is deliberately omitted for every other codec: in HEVC, NAL type 6 is a picture slice rather than user data, so removing it would corrupt the video.

When the JPEG quantization option is enabled, FFmpeg re-encodes the image so its compression tables are replaced with the encoder's standard ones:

```cmd
ffmpeg -hide_banner -nostdin -loglevel error -y -i "input" -map_metadata -1 -q:v 2 -fflags +bitexact -flags:v +bitexact "output"
```

## qpdf

Evanesco bundles a Windows build of qpdf.

- Website: https://qpdf.sourceforge.io/
- Source: https://github.com/qpdf/qpdf
- Bundled version: 12.3.2 (msvc64 build)

qpdf is written by Jay Berkenbilt and is licensed under the Apache License, Version 2.0. It is not written by Evanesco's author and remains under its upstream license terms. The license text is included as `LICENSE.html` inside the embedded qpdf package.

The bundled package contains `qpdf.exe`, its library `qpdf30.dll`, and the Microsoft Visual C++ runtime libraries that build requires. Evanesco invokes `qpdf.exe` as a separate external process and is not linked against qpdf libraries.

## How Evanesco uses qpdf

ExifTool edits PDFs incrementally: metadata is removed from view but the superseded objects stay physically in the file. When PDF rebuilding is enabled, Evanesco follows the ExifTool pass with qpdf, which constructs a new document containing only the original page tree:

```cmd
qpdf --empty --pages "input" -- "output"
```

Starting from an empty document drops the information dictionary and the catalog metadata, and writing a fresh file discards the superseded objects rather than appending over them. Because the new document is built from the page tree alone, structures that live outside it — outlines, attachments, and the AcroForm catalog — are not carried across. That is why this is an opt-in setting rather than the default.
