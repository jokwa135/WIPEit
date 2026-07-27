# Evanesco Microsoft Store listing

## Language

English (United States)

## Category

- Primary: Security
- Secondary: Utilities & tools

## Pricing

Free

## Short description

Remove identifying metadata from photos, videos, audio, and PDFs—entirely
offline on your Windows PC.

## Description

Evanesco is a focused privacy utility that removes hidden metadata from files
and folders without uploading them.

Drop a file or folder into Evanesco and choose Remove Metadata to clean it
locally. Images and PDFs are processed with ExifTool. Video and audio files are
rebuilt with FFmpeg using stream copy, so their media streams are not
re-encoded.

Evanesco can remove:

- EXIF, GPS, XMP, and IPTC data from supported images
- Container and stream metadata from supported video and audio files
- H.264 bitstream SEI, which carries encoder identification inside the video
  data itself and survives an ordinary container remux
- Chapters, embedded cover art, and telemetry data tracks
- PDF metadata
- Windows Zone.Identifier download-origin data
- File-system created, modified, and accessed timestamps

Video offers three cleaning levels. Standard is a lossless remux with no quality
loss. Deep re-encodes to replace the source device's compression fingerprint.
Maximum adds denoising and halves the resolution to reduce camera sensor-noise
identification, at a visible cost to image quality. Deep and Maximum support a
crop region for removing burned-in text.

Rewrite Metadata lets you replace existing metadata with a generic, randomized,
or custom identity.

Privacy is the point: Evanesco runs offline, includes no telemetry or analytics,
requires no account, and never uploads your files.

Important: Evanesco modifies selected files in place. Its changes cannot be
undone. Test on copies before processing important files.

What Evanesco does not remove: robust or forensic watermarks, which are built to
survive re-encoding; the camera sensor noise fingerprint that can link footage to
an individual device (the Maximum level reduces it but does not erase it);
anything visible in the picture, such as burned-in timestamps or watermarks; and,
at the Standard level, encoder identification stored in HEVC extradata, which no
stream-copy method can reach.

Evanesco also removes C2PA Content Credentials, the standard used to mark
AI-generated media. Platforms that rely on them to apply an automatic
"AI-generated" label will not see them after processing.

Office documents can optionally have comments, speaker notes, and tracked change
history removed. Hidden worksheets are reported by name and only removed if you
ask, because visible sheets often reference them. The hidden areas of cropped
images are not removed.

Office files such as DOCX, XLSX, and PPTX are supported. PDF cleanup is
incremental by default and may not physically remove prior PDF object data; an
optional rebuild reconstructs the document so it does, at the cost of dropping
document outlines, attachments, and form definitions.

## Features

- Fully offline file processing
- Removes image, video, audio, and PDF metadata
- Strips H.264 bitstream SEI encoder identification
- Three video cleaning levels, from lossless to aggressive
- Optional crop region for burned-in text
- Progress display and cancellation for long operations
- Recursive folder processing
- Removes Windows download-origin data
- Resets file-system timestamps
- Rewrites metadata with generic, randomized, or custom values
- Lossless video and audio remuxing
- No accounts, telemetry, analytics, or uploads

## What's new

Version 1.3.0 adds H.264 bitstream SEI stripping, which removes encoder
identification carried inside the video data rather than in the container. Video
now offers three cleaning levels — Standard (lossless), Deep, and Maximum — with
an optional crop region, progress display, and cancellation. Rewrite Metadata now
correctly stamps make, model, and software on MP4 files, which earlier versions
silently dropped. Documentation now states plainly what Evanesco does not
remove.

## Restricted capability justification

Partner Center requires a written justification for the `runFullTrust`
capability. Paste this into the submission's restricted capability field:

> Evanesco is a packaged Win32 desktop application, not a UWP app. It requires
> runFullTrust for two reasons.
>
> First, its core function is reading and rewriting user-selected files and
> folders anywhere on disk. The user drags a file or folder onto the window and
> the application removes metadata in place, or writes a cleaned copy alongside
> the original. Recursive folder processing is a primary feature.
>
> Second, it launches bundled command-line tools as child processes — ExifTool,
> FFmpeg, FFprobe, and qpdf — which do the actual metadata removal and media
> processing.
>
> Neither arbitrary file system access nor child process creation is available
> to an AppContainer application. The app makes no network connections, collects
> no telemetry, and requires no account; it operates entirely offline on files
> the user explicitly selects.

## Screenshots

`packaging/Screenshots/01-main-window.png` (1366x768) shows the main window.
Additional screenshots of the Settings tabs (Video, Images, Documents,
Filesystem) are worth adding before submission — a single screenshot of an empty
window undersells the product.

## Privacy policy URL

Required for submission. `PRIVACY.md` in this repository is the source, but
reviewers sometimes reject raw file links; a rendered GitHub page or a hosted
copy is safer.

## Search terms

- metadata remover
- EXIF cleaner
- privacy
- GPS remover
- file cleaner
- photo privacy
- video metadata

## Applicable license terms

MIT License. Copyright (c) 2026 jokwa135.

Permission is hereby granted, free of charge, to any person obtaining a copy of
this software and associated documentation files (the "Software"), to deal in
the Software without restriction, including without limitation the rights to
use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of
the Software, and to permit persons to whom the Software is furnished to do so,
subject to the conditions in the included MIT License.

The software is provided "as is", without warranty of any kind, express or
implied.

## Copyright

Copyright (c) 2026 jokwa135

## Developed by

jokwa135
