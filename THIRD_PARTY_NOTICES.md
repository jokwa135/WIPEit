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

The `-r` flag is used only for folders.
