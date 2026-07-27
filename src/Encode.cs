using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Evanesco
{
    // How hard Evanesco works on a video file.
    //
    // Standard is the historical behaviour: a stream copy, so pixels are
    // untouched. Deep and Maximum decode and re-encode, which is the only way
    // to reach data that lives in the pixels or in HEVC extradata -- at the
    // cost of one compression generation.
    public enum EncodeTier
    {
        Standard,
        Deep,
        Maximum
    }

    public sealed class CropRegion
    {
        public int Width;
        public int Height;
        public int X;
        public int Y;
    }

    public sealed class EncodeOptions
    {
        public EncodeTier Tier = EncodeTier.Standard;

        // Percentage trimmed from each dimension before re-encoding. A small
        // punch-in desynchronises the pixel grid, which degrades sensor-noise
        // (PRNU) correlation. It does not defeat robust watermarking, whose
        // detectors resynchronise over scale and translation by design.
        public double ZoomPercent = 1.0;

        public CropRegion Crop;

        // Maximum only. Scales back up to the original frame size in the same
        // filter chain, after the downscale has already discarded the detail.
        // Nothing removed comes back -- the upscale interpolates from what
        // survived -- but the clip regains its original dimensions using a good
        // resampler instead of whatever the player or platform would use, and it
        // costs no extra encode generation because it happens in one pass.
        public bool RestoreResolution;
    }

    // What ffprobe reports about the first video stream, plus container
    // duration. Every field is optional: audio-only inputs return duration
    // alone.
    public sealed class MediaInfo
    {
        public string VideoCodec;
        public string PixelFormat;
        public string ColorTransfer;
        public int Width;
        public int Height;
        public double DurationSeconds;

        public bool HasVideo
        {
            get { return !string.IsNullOrEmpty(VideoCodec) && Width > 0 && Height > 0; }
        }

        // PQ and HLG are the two transfer functions in real HDR use. Anything
        // else -- including ffprobe's "unknown" -- is treated as SDR.
        public bool IsHdr
        {
            get
            {
                return ColorTransfer == "smpte2084" || ColorTransfer == "arib-std-b67";
            }
        }

        public bool IsTenBit
        {
            get
            {
                return !string.IsNullOrEmpty(PixelFormat)
                    && PixelFormat.IndexOf("10", StringComparison.Ordinal) >= 0;
            }
        }
    }

    public static class Encode
    {
        private const string ProbeEntries =
            "stream=codec_name,pix_fmt,width,height,color_transfer:format=duration";

        public static string BuildFFprobeInfoArguments(string path)
        {
            if (!File.Exists(path))
                throw new ArgumentException("Input file does not exist.", "path");

            return "-v error -select_streams v:0 "
                + "-show_entries " + ProbeEntries + " "
                + "-of default=noprint_wrappers=1 "
                + Core.QuoteWindowsArgument(path);
        }

        // ffprobe emits one "key=value" per line and omits keys it cannot
        // determine, so absence is normal rather than an error.
        public static MediaInfo ParseMediaInfo(string probeOutput)
        {
            MediaInfo info = new MediaInfo();
            if (string.IsNullOrEmpty(probeOutput))
                return info;

            string[] lines = probeOutput.Split(
                new char[] { '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries);

            foreach (string line in lines)
            {
                int split = line.IndexOf('=');
                if (split <= 0)
                    continue;

                string key = line.Substring(0, split).Trim();
                string value = line.Substring(split + 1).Trim();
                if (value.Length == 0 || value == "N/A" || value == "unknown")
                    continue;

                if (key == "codec_name")
                    info.VideoCodec = value.ToLowerInvariant();
                else if (key == "pix_fmt")
                    info.PixelFormat = value.ToLowerInvariant();
                else if (key == "color_transfer")
                    info.ColorTransfer = value.ToLowerInvariant();
                else if (key == "width")
                    info.Width = ParseInt(value);
                else if (key == "height")
                    info.Height = ParseInt(value);
                else if (key == "duration")
                    info.DurationSeconds = ParseDouble(value);
            }

            return info;
        }

        private static int ParseInt(string value)
        {
            int parsed;
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)
                ? parsed
                : 0;
        }

        private static double ParseDouble(string value)
        {
            double parsed;
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                ? parsed
                : 0;
        }

        // H.264 requires even dimensions in 4:2:0, so every computed size is
        // rounded down to an even number.
        internal static int MakeEven(int value)
        {
            return value - (value % 2);
        }

        // Trims a requested crop to fit the real frame so a stale or hand-typed
        // region cannot produce an ffmpeg error mid-run. An origin outside the
        // frame is dropped rather than pulled back inside: silently relocating
        // someone's region is worse than ignoring it. Offsets are forced even so
        // 4:2:0 chroma stays aligned.
        internal static CropRegion ClampCrop(CropRegion crop, int frameWidth, int frameHeight)
        {
            if (crop == null || crop.X < 0 || crop.Y < 0)
                return null;
            if (crop.X >= frameWidth || crop.Y >= frameHeight)
                return null;

            int x = MakeEven(crop.X);
            int y = MakeEven(crop.Y);
            int width = MakeEven(Math.Min(crop.Width, frameWidth - x));
            int height = MakeEven(Math.Min(crop.Height, frameHeight - y));
            if (width < 2 || height < 2)
                return null;

            return new CropRegion { Width = width, Height = height, X = x, Y = y };
        }

        public static string BuildVideoFilter(MediaInfo info, EncodeOptions options)
        {
            if (options == null)
                throw new ArgumentNullException("options");
            if (info == null || !info.HasVideo || options.Tier == EncodeTier.Standard)
                return "";

            StringBuilder chain = new StringBuilder();
            int width = info.Width;
            int height = info.Height;

            CropRegion crop = ClampCrop(options.Crop, width, height);
            if (crop != null)
            {
                Append(chain, "crop=" + crop.Width + ":" + crop.Height
                    + ":" + crop.X + ":" + crop.Y);
                width = crop.Width;
                height = crop.Height;
            }

            if (options.ZoomPercent > 0)
            {
                double keep = (100.0 - options.ZoomPercent) / 100.0;
                int zoomWidth = MakeEven((int)Math.Round(width * keep));
                int zoomHeight = MakeEven((int)Math.Round(height * keep));
                if (zoomWidth >= 2 && zoomHeight >= 2
                    && (zoomWidth != width || zoomHeight != height))
                {
                    Append(chain, "crop=" + zoomWidth + ":" + zoomHeight);
                    width = zoomWidth;
                    height = zoomHeight;
                }
            }

            if (options.Tier == EncodeTier.Maximum)
            {
                // Denoise attacks the noise residual PRNU lives in; halving the
                // resolution averages several sensor photosites into each output
                // pixel, which attenuates it further. Both are visible.
                Append(chain, "hqdn3d=8:6:12:9");

                // Halve the height, but never below 240p -- past that the clip
                // stops being useful and the tier is meant to cost quality, not
                // destroy the file. 720p lands at 356 and 1080p at 534, both of
                // which must pass.
                int target = MakeEven(height / 2);
                if (target >= 240)
                {
                    Append(chain, "scale=-2:" + target + ":flags=lanczos");

                    if (options.RestoreResolution)
                    {
                        // With no crop, go back to the exact source frame: the
                        // 1% punch-in leaves aspect off by well under a tenth of
                        // a percent, and matching the original size is what the
                        // option promises. With a crop, restore the post-crop
                        // size instead so the picture is not stretched.
                        int restoreWidth = crop == null ? MakeEven(info.Width) : width;
                        int restoreHeight = crop == null ? MakeEven(info.Height) : height;
                        Append(chain, "scale=" + restoreWidth + ":" + restoreHeight
                            + ":flags=lanczos");
                    }
                }
            }

            return chain.ToString();
        }

        private static void Append(StringBuilder chain, string filter)
        {
            if (chain.Length > 0)
                chain.Append(',');

            chain.Append(filter);
        }

        internal static string PixelFormatFor(MediaInfo info)
        {
            return info != null && info.IsTenBit ? "yuv420p10le" : "yuv420p";
        }

        internal static int ConstantRateFactorFor(EncodeTier tier)
        {
            return tier == EncodeTier.Maximum ? 20 : 18;
        }

        public static string BuildFFmpegArguments(
            string inputPath,
            string outputPath,
            MediaInfo info,
            EncodeOptions options,
            RewriteProfile profile)
        {
            if (!File.Exists(inputPath))
                throw new ArgumentException("Input file does not exist.", "inputPath");
            if (string.IsNullOrWhiteSpace(outputPath))
                throw new ArgumentException("Output path is required.", "outputPath");
            if (options == null)
                throw new ArgumentNullException("options");
            if (options.Tier == EncodeTier.Standard)
                throw new ArgumentException("Standard tier does not re-encode.", "options");

            StringBuilder builder = new StringBuilder();
            builder.Append("-hide_banner -nostdin -loglevel error -progress pipe:1 -y ");
            builder.Append("-i ").Append(Core.QuoteWindowsArgument(inputPath)).Append(' ');
            builder.Append("-map 0:V:0? -map 0:a? ");
            builder.Append("-map_metadata -1 -map_chapters -1 ");

            if (profile != null)
                Rewrite.AppendProfileMetadata(builder, profile);

            string filter = BuildVideoFilter(info, options);
            if (filter.Length > 0)
                builder.Append("-vf ").Append(Core.QuoteWindowsArgument(filter)).Append(' ');

            string pixelFormat = PixelFormatFor(info);
            builder.Append("-c:v libx264 -preset medium -crf ")
                .Append(ConstantRateFactorFor(options.Tier).ToString(CultureInfo.InvariantCulture))
                .Append(" -pix_fmt ").Append(pixelFormat).Append(' ');
            if (pixelFormat == "yuv420p10le")
                builder.Append("-profile:v high10 ");

            // HDR survives only if the transfer characteristics travel with the
            // re-encode; without this the output is a washed-out SDR file.
            if (info != null && info.IsHdr)
            {
                builder.Append("-color_trc ").Append(info.ColorTransfer).Append(' ');
                builder.Append("-colorspace bt2020nc -color_primaries bt2020 ");
            }

            // x264 stamps its own build string and full parameter list into SEI,
            // so the same filter that cleans the source also cleans our output.
            builder.Append("-bsf:v filter_units=remove_types=6 ");
            builder.Append("-c:a aac -b:a 192k ");
            builder.Append("-movflags use_metadata_tags+faststart ");
            builder.Append("-fflags +bitexact -flags:v +bitexact -flags:a +bitexact ");
            builder.Append(Core.QuoteWindowsArgument(outputPath));
            return builder.ToString();
        }

        // ffmpeg -progress writes "out_time_ms=<microseconds>" lines. Despite
        // the name the unit is microseconds, so the divisor is 1,000,000.
        public static double ParseProgressSeconds(string line)
        {
            if (string.IsNullOrEmpty(line))
                return -1;

            const string key = "out_time_ms=";
            int found = line.IndexOf(key, StringComparison.Ordinal);
            if (found < 0)
                return -1;

            int start = found + key.Length;
            int end = start;
            while (end < line.Length && char.IsDigit(line[end]))
                end++;

            if (end == start)
                return -1;

            double microseconds;
            if (!double.TryParse(
                line.Substring(start, end - start),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out microseconds))
            {
                return -1;
            }

            return microseconds / 1000000.0;
        }

        // ffmpeg closes the -progress stream with "progress=end". Without
        // treating that as completion the bar stops on whatever the last timed
        // sample was, which is almost never exactly 100.
        public static bool IsProgressEnd(string line)
        {
            return !string.IsNullOrEmpty(line)
                && line.Trim() == "progress=end";
        }

        public static int ProgressPercent(double elapsedSeconds, double totalSeconds)
        {
            if (totalSeconds <= 0 || elapsedSeconds < 0)
                return 0;

            int percent = (int)Math.Floor(elapsedSeconds / totalSeconds * 100.0);
            return Math.Max(0, Math.Min(100, percent));
        }
    }
}
