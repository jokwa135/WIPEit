using System;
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

        public static string BuildExifToolDirectoryExcludes()
        {
            StringBuilder excludes = new StringBuilder();
            foreach (string extension in FFmpegExtensions)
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

        public static string BuildFFmpegArguments(string inputPath, string outputPath)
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
                + "-fflags +bitexact -flags:v +bitexact -flags:a +bitexact "
                + QuoteWindowsArgument(outputPath);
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
    }
}
