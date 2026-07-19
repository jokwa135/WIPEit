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

FFmpeg is a trademark of Fabrice Bellard, originator of the FFmpeg project. FFmpeg is not written by Evanesco's author and remains under its upstream license terms (the bundled build is licensed under the GNU General Public License version 3; the full license text is included as `LICENSE.txt` inside the embedded FFmpeg package). Evanesco invokes `ffmpeg.exe` as a separate external process and is not linked against FFmpeg libraries. FFmpeg source code corresponding to the bundled build is available from the build provider and from ffmpeg.org at the links above.

## How Evanesco uses FFmpeg

For video and audio files, Evanesco performs a lossless remux that copies every real video/audio/subtitle stream untouched while dropping all metadata, chapters, data streams (e.g. GPS telemetry tracks), and attachments:

```cmd
ffmpeg -hide_banner -nostdin -loglevel error -y -i "input" -map 0:V? -map 0:a? -map 0:s? -map_metadata -1 -map_chapters -1 -c copy -fflags +bitexact -flags:v +bitexact -flags:a +bitexact "output"
```

Because `-c copy` never re-encodes, audio and video quality is bit-for-bit identical to the original.
