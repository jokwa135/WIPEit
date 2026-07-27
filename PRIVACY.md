# Evanesco privacy policy

Last updated: July 23, 2026

Evanesco processes files entirely on the user's Windows device.

Evanesco does not collect, transmit, sell, share, or store personal information,
file contents, file metadata, usage data, analytics, diagnostics, advertising
identifiers, or telemetry. Evanesco does not require an account and does not
connect to an online service.

Files selected by the user are processed locally by Evanesco and its bundled
copies of ExifTool and FFmpeg. Temporary copies of those tools are extracted to
the device's temporary storage while Evanesco is running. User-selected files
are not uploaded.

Evanesco modifies selected files in place. Metadata removal and timestamp
changes cannot be undone by Evanesco. Users should work on copies of important
files.

## Limits of what Evanesco removes

Evanesco removes metadata and bitstream-level identifiers. It does not remove
identifying information carried in the image or audio content itself. Users
relying on Evanesco to protect their identity should understand the following
before doing so.

Evanesco does not remove robust or forensic watermarks, which are designed to
survive re-encoding and geometric changes. It does not remove the camera sensor
noise fingerprint (PRNU) that can link footage to the individual device that
recorded it; the Maximum video level reduces it but does not erase it. It does
not remove anything visible in the picture, such as burned-in timestamps,
watermarks, faces, or on-screen documents.

At the Standard video level, encoder identification stored in HEVC `hvcC`
extradata is not removed, because no stream-copy method can reach it. The Deep
and Maximum levels replace it by re-encoding.

Evanesco removes C2PA Content Credentials, the provenance standard used to mark
AI-generated media, along with all other metadata. Platforms that rely on those
credentials to apply an automatic "AI-generated" label will not see them after
processing. Users cleaning synthetic media should disclose it by other means.

By default, PDF metadata is removed from view but may remain physically present
in the file, because ExifTool edits PDFs incrementally. Enabling the PDF
rebuilding option reconstructs the document with qpdf so the superseded data is
physically discarded; document outlines, attachments, and form definitions are
not carried across when it does.

Office documents can additionally carry comments, speaker notes, tracked change
history, and hidden worksheets. Evanesco can remove these, but only when the
user enables each one, because they alter the document rather than its metadata.
Hidden worksheets are reported by name but not removed unless explicitly
requested, since visible sheets frequently reference them. The hidden areas of
cropped images are not removed.

A fuller explanation is in the project README.

Questions or privacy requests can be submitted at:
https://github.com/jokwa135/Evanesco/issues
