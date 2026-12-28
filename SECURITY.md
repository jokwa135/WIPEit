# Security

WIPEit processes files entirely locally on your machine with no cloud services or telemetry.

Do not attach private or sensitive files to public issue reports. Instead, describe the file format, WIPEit version, sanitized verification report output, and reproduction steps.

On Windows, WIPEit bundles ExifTool, FFmpeg/FFprobe, and qpdf as external subprocesses. When upstream security updates ship for any bundled engine, WIPEit releases are rebuilt with the updated packages.
