using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Evanesco
{
    public static class Core
    {
        // Container formats routed to ffmpeg for a lossless remux. ExifTool
        // cannot write several of these (MKV, WebM, AVI) and leaves
        // stream-level metadata behind in the rest.
        private static readonly string[] FFmpegExtensions = new string[]
        {
            "mp4", "m4v", "mov", "3gp", "3g2", "mkv", "webm", "avi", "wmv",
            "flv", "mpg", "mpeg", "ts", "mts", "m2ts",
            "mp3", "m4a", "m4b", "aac", "flac", "ogg", "oga", "opus", "wav",
            "wma", "aiff", "aif", "mka"
        };

        // Formats that cannot carry a video stream, so the codec probe that
        // decides on SEI filtering is skipped for them. Container formats that
        // could hold video (m4a, mka, ogg) are deliberately left out.
        private static readonly string[] AudioOnlyExtensions = new string[]
        {
            "mp3", "aac", "flac", "wav", "wma", "aiff", "aif"
        };

        public static string QuoteWindowsArgument(string value)
        {
            if (value == null)
                throw new ArgumentNullException("value");

            StringBuilder result = new StringBuilder("\"");
            int backslashes = 0;

            foreach (char character in value)
            {
                if (character == '\\')
                {
                    backslashes++;
                }
                else
                {
                    if (character == '"')
                        result.Append('\\', backslashes * 2 + 1);
                    else
                        result.Append('\\', backslashes);

                    result.Append(character);
                    backslashes = 0;
                }
            }

            result.Append('\\', backslashes * 2);
            return result.Append('"').ToString();
        }

        public static bool IsFFmpegFile(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;

            string extension = Path.GetExtension(path);
            if (string.IsNullOrEmpty(extension))
                return false;

            extension = extension.TrimStart('.').ToLowerInvariant();
            foreach (string candidate in FFmpegExtensions)
            {
                if (candidate == extension)
                    return true;
            }

            return false;
        }

        // ExifTool is told to skip anything Evanesco cleans with a different
        // tool: media goes to FFmpeg, Office packages are rewritten directly.
        public static string BuildExifToolDirectoryExcludes()
        {
            StringBuilder excludes = new StringBuilder();
            foreach (string extension in FFmpegExtensions)
                excludes.Append("--ext ").Append(extension).Append(' ');

            foreach (string extension in OfficeCleaner.AllExtensions())
                excludes.Append("--ext ").Append(extension).Append(' ');

            return excludes.ToString();
        }

        public static string BuildExifToolArguments(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path))
                throw new ArgumentException("Path does not exist.", "path");

            return "-api LargeFileSupport=1 "
                + "-all= "
                + "-QuickTime:CreateDate= -QuickTime:ModifyDate= "
                + "-TrackCreateDate= -TrackModifyDate= "
                + "-MediaCreateDate= -MediaModifyDate= "
                + "-overwrite_original "
                + (Directory.Exists(path) ? BuildExifToolDirectoryExcludes() + "-r " : "")
                + QuoteWindowsArgument(path);
        }

        public static bool NeedsCodecProbe(string path)
        {
            if (!IsFFmpegFile(path))
                return false;

            string extension = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
            foreach (string candidate in AudioOnlyExtensions)
            {
                if (candidate == extension)
                    return false;
            }

            return true;
        }

        // Asks ffprobe for the first video stream's codec and nothing else, so
        // a clean run prints a bare token such as "h264" and a file with no
        // video stream prints nothing at all.
        public static string BuildFFprobeArguments(string path)
        {
            if (!File.Exists(path))
                throw new ArgumentException("Input file does not exist.", "path");

            return "-v error -select_streams v:0 "
                + "-show_entries stream=codec_name "
                + "-of default=noprint_wrappers=1:nokey=1 "
                + QuoteWindowsArgument(path);
        }

        // Anything other than a single bare token means no video stream or an
        // ffprobe error, and is treated as "codec unknown" so that no
        // bitstream filter is applied.
        public static string ParseVideoCodec(string probeOutput)
        {
            if (string.IsNullOrEmpty(probeOutput))
                return null;

            string[] lines = probeOutput.Split(
                new char[] { '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0)
                return null;

            string codec = lines[0].Trim();
            if (codec.Length == 0)
                return null;

            foreach (char character in codec)
            {
                if (!char.IsLetterOrDigit(character) && character != '_' && character != '-')
                    return null;
            }

            return codec.ToLowerInvariant();
        }

        // H.264 keeps encoder SEI (x264 build string, full encode parameters,
        // timecode, vendor UUIDs) as NAL type 6 in the packet stream, where a
        // bitstream filter drops it during stream copy. HEVC instead stores
        // that SEI in hvcC extradata, which no stream-copy filter rewrites --
        // verified against filter_units, hevc_metadata, and an Annex B
        // round-trip. Clearing it there needs a re-encode.
        public static string BuildSeiFilterArgument(string videoCodec)
        {
            return videoCodec == "h264" ? "-bsf:v filter_units=remove_types=6 " : "";
        }

        public static string BuildFFmpegArguments(
            string inputPath,
            string outputPath,
            string videoCodec)
        {
            if (!File.Exists(inputPath))
                throw new ArgumentException("Input file does not exist.", "inputPath");
            if (string.IsNullOrWhiteSpace(outputPath))
                throw new ArgumentException("Output path is required.", "outputPath");

            // Stream copy: no re-encode, so quality is untouched. Real video,
            // audio, and subtitle streams are kept; data/attachment streams
            // (telemetry such as GPS tracks, embedded cover art) and chapters
            // are dropped. bitexact stops ffmpeg writing its own encoder tag.
            return "-hide_banner -nostdin -loglevel error -y "
                + "-i " + QuoteWindowsArgument(inputPath) + " "
                + "-map 0:V? -map 0:a? -map 0:s? "
                + "-map_metadata -1 -map_chapters -1 "
                + "-c copy "
                + BuildSeiFilterArgument(videoCodec)
                + "-fflags +bitexact -flags:v +bitexact -flags:a +bitexact "
                + QuoteWindowsArgument(outputPath);
        }

        // Copy-mode destinations sit beside the original rather than in a
        // separate tree, so the cleaned file is obvious in the same folder the
        // user was already looking at. A numeric suffix is appended rather than
        // overwriting anything that is already there.
        public static string BuildCopyOutputPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Path is required.", "path");

            string directory = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(directory))
                directory = ".";

            string name = Path.GetFileNameWithoutExtension(path);
            string extension = Path.GetExtension(path);

            string candidate = Path.Combine(directory, name + ".cleaned" + extension);
            int counter = 2;
            while (File.Exists(candidate) || Directory.Exists(candidate))
            {
                candidate = Path.Combine(
                    directory,
                    name + ".cleaned-" + counter.ToString(CultureInfo.InvariantCulture) + extension);
                counter++;
            }

            return candidate;
        }

        public static string BuildCopyOutputDirectory(string directoryPath)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
                throw new ArgumentException("Path is required.", "directoryPath");

            string trimmed = directoryPath.TrimEnd(
                Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string parent = Path.GetDirectoryName(trimmed);
            string name = Path.GetFileName(trimmed);
            if (string.IsNullOrEmpty(parent))
                parent = ".";

            string candidate = Path.Combine(parent, name + "-cleaned");
            int counter = 2;
            while (File.Exists(candidate) || Directory.Exists(candidate))
            {
                candidate = Path.Combine(
                    parent,
                    name + "-cleaned-" + counter.ToString(CultureInfo.InvariantCulture));
                counter++;
            }

            return candidate;
        }

        // Mirrors a source tree so cleaning can run against the copy. Temp
        // files from an interrupted earlier run are not carried over.
        public static void CopyTree(string source, string destination)
        {
            Directory.CreateDirectory(destination);

            foreach (string directory in Directory.GetDirectories(
                source, "*", SearchOption.AllDirectories))
            {
                Directory.CreateDirectory(
                    Path.Combine(destination, directory.Substring(source.Length).TrimStart(
                        Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
            }

            foreach (string file in Directory.GetFiles(
                source, "*", SearchOption.AllDirectories))
            {
                if (file.IndexOf(".evanesco-tmp", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                string relative = file.Substring(source.Length).TrimStart(
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                File.Copy(file, Path.Combine(destination, relative), true);
            }
        }

        public static string BuildFFmpegTempPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Path is required.", "path");

            string directory = Path.GetDirectoryName(path);
            string name = Path.GetFileNameWithoutExtension(path);
            string extension = Path.GetExtension(path);
            return Path.Combine(
                string.IsNullOrEmpty(directory) ? "." : directory,
                name + ".evanesco-tmp" + extension);
        }

        private static readonly string[] JpegExtensions = new string[]
        {
            "jpg", "jpeg", "jpe", "jfif"
        };

        public static bool IsJpegFile(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;

            string extension = Path.GetExtension(path);
            if (string.IsNullOrEmpty(extension))
                return false;

            extension = extension.TrimStart('.').ToLowerInvariant();
            foreach (string candidate in JpegExtensions)
            {
                if (candidate == extension)
                    return true;
            }

            return false;
        }

        // Every camera and editor uses characteristic JPEG quantization tables,
        // which survive tag stripping because they are part of the compression
        // structure rather than metadata. Re-encoding replaces them with the
        // encoder's standard tables. This costs a compression generation, so it
        // is opt-in in the same way the video re-encode levels are.
        public static string BuildJpegNormalizeArguments(string inputPath, string outputPath)
        {
            if (!File.Exists(inputPath))
                throw new ArgumentException("Input file does not exist.", "inputPath");
            if (string.IsNullOrWhiteSpace(outputPath))
                throw new ArgumentException("Output path is required.", "outputPath");

            return "-hide_banner -nostdin -loglevel error -y "
                + "-i " + QuoteWindowsArgument(inputPath) + " "
                + "-map_metadata -1 "
                + "-q:v 2 "
                + "-fflags +bitexact -flags:v +bitexact "
                + QuoteWindowsArgument(outputPath);
        }

        public static bool IsPdfFile(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;

            return string.Equals(
                Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase);
        }

        // ExifTool edits PDFs incrementally: the old metadata is removed from
        // view but stays physically in the file. Rebuilding the document from
        // its pages alone drops the document information dictionary and the
        // catalog metadata, and physically discards the superseded objects.
        //
        // The tradeoff is that document-level structures which are not part of
        // a page -- outlines, attachments, the AcroForm catalog -- do not carry
        // over, which is why this is opt-in rather than the default.
        public static string BuildQpdfArguments(string inputPath, string outputPath)
        {
            if (!File.Exists(inputPath))
                throw new ArgumentException("Input file does not exist.", "inputPath");
            if (string.IsNullOrWhiteSpace(outputPath))
                throw new ArgumentException("Output path is required.", "outputPath");

            return "--empty --pages " + QuoteWindowsArgument(inputPath)
                + " -- " + QuoteWindowsArgument(outputPath);
        }

        public static string BuildOfficeTempPath(string path)
        {
            return BuildFFmpegTempPath(path);
        }
    }
}
