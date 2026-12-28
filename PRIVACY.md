# WIPEit Privacy Policy

WIPEit processes files 100% locally on your device.

WIPEit does not collect, transmit, sell, share, or store personal information, file contents, file metadata, usage analytics, crash diagnostics, or telemetry. WIPEit requires no account and makes no outbound network requests. (Optional local ISLEit integration communicates only over `127.0.0.1` loopback with an authenticated local token.)

## Copy Mode vs In-Place Mode

WIPEit defaults to **Copy** mode, writing cleaned copies beside the originals (`name.cleaned.ext`) so your original files remain untouched. When you explicitly switch to **In-Place** mode, modifications and timestamp resets cannot be undone. Destructive document operations (such as removing hidden Excel worksheets) automatically enforce Copy mode.

## Honest Limits

WIPEit cleans metadata, container/stream tags, H.264 SEI bitstream payloads, Office/OpenDocument XML properties and opt-in content leaks, NTFS alternate data streams, and filesystem timestamps. It does not remove:

- Robust/forensic watermarks (Digimarc, NexGuard, Cinavia) embedded in perceptual media coefficients
- Camera sensor noise fingerprints (PRNU) completely (Maximum video level attenuates it through denoising and downscaling, but does not guarantee erasure)
- Anything visible in the image or video pixels (unless cropped out via the Crop region)
- HEVC bitstream SEI in Standard lossless mode (stored in `hvcC` extradata; use Deep or Maximum to re-encode and replace it)
- Hidden uncropped regions of cropped images inside Office documents

C2PA Content Credentials are stripped along with other metadata. If you clean synthetic/AI-generated media, disclose it separately where required.

Questions or privacy reports: https://github.com/jokwa135/WIPEit/issues
