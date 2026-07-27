# Support

Evanesco is a personal utility, released free and open source.

Maintenance and support are **best-effort**. There is no service level, no
guaranteed response time, and no warranty. You are welcome to fork the project,
inspect the source, or build your own copy.

**Before using Evanesco on files that matter, test on copies** — or enable
*Clean to a copy*, which leaves the original untouched.

## Reporting a problem

Open an issue on the [issue tracker](https://github.com/jokwa135/Evanesco/issues).

The single most useful thing you can include is **the contents of the black
output box** at the bottom of the window, including the Verification section.
That is usually enough on its own to identify what happened.

Please check the [documented limitations](README.md#what-evanesco-does-not-remove)
first. A tool that states what it cannot do is only useful if the statements are
read — several of the things people report as bugs are limits that no metadata
tool can overcome.

## Frequently asked

### It says the metadata is gone, but a forensic tool still identifies my camera

That is expected, and it is documented. Camera sensor noise (PRNU) is a physical
fingerprint present in the image itself, not metadata. The Maximum level reduces
it through denoising and downscaling but cannot remove it. This only matters if
someone has the camera, or reference footage from it, to compare against.

### It did not remove a watermark

Robust and forensic watermarks are specifically designed to survive re-encoding,
cropping, scaling, and format changes. Nothing Evanesco does will remove them,
and any tool claiming otherwise is either wrong or destroying the picture. These
marks are applied by distribution systems, not by cameras, so footage you shot
yourself will not carry them.

### My HEVC video still contains encoder information

At the Standard level, yes. HEVC stores that data in `hvcC` extradata, which no
stream-copy method can rewrite. The Deep and Maximum levels replace it by
re-encoding. The verification report tells you when this applies to your file.

### Windows says the app is unsafe, or SmartScreen blocks it

The GitHub release binary is not code-signed, so SmartScreen warns about it.
Choose **More info → Run anyway** if you trust the source. If you would rather
not, install from the Microsoft Store instead — Store packages are signed by
Microsoft.

### Why is the app so large?

It bundles ExifTool, FFmpeg, FFprobe, and qpdf inside a single executable so
there is nothing to install and nothing to configure. That toolchain is most of
the download.

### Can I get my file back?

No. Evanesco modifies files in place unless *Clean to a copy* is enabled, and it
keeps no backups. This is stated in the app and in the README. If the file
mattered, work on a copy.

### Does it work offline?

Entirely. Evanesco makes no network connections, has no telemetry, and requires
no account.

## Security issues

If you find something with security implications, please report it privately
through GitHub's security advisory feature rather than opening a public issue.
