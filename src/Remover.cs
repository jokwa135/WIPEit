using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Evanesco
{
    internal static class Remover
    {
        // --- Remove: strip all metadata, in-file and filesystem-level. ---

        public static async Task<ToolResult> RemoveAsync(
            string exifToolPath,
            string ffmpegPath,
            string path)
        {
            if (Directory.Exists(path))
                return await ProcessDirectoryAsync(exifToolPath, ffmpegPath, path, null);

            ToolResult result;
            if (Core.IsFFmpegFile(path))
                result = await StripMediaFileAsync(ffmpegPath, path, null);
            else
                result = await ToolRunner.RunAsync(exifToolPath, Core.BuildExifToolArguments(path));

            FileSystemScrub.Scrub(path);
            return result;
        }

        // --- Rewrite: strip all metadata, then stamp the chosen profile. ---

        public static async Task<ToolResult> RewriteAsync(
            string exifToolPath,
            string ffmpegPath,
            string path,
            RewriteProfile profile)
        {
            if (profile == null)
                throw new ArgumentNullException("profile");

            if (Directory.Exists(path))
                return await ProcessDirectoryAsync(exifToolPath, ffmpegPath, path, profile);

            ToolResult result;
            if (Core.IsFFmpegFile(path))
                result = await StripMediaFileAsync(ffmpegPath, path, profile);
            else
                result = await ToolRunner.RunAsync(
                    exifToolPath,
                    Rewrite.BuildExifToolArguments(path, profile));

            FileSystemScrub.Scrub(path);
            return result;
        }

        private static async Task<ToolResult> ProcessDirectoryAsync(
            string exifToolPath,
            string ffmpegPath,
            string path,
            RewriteProfile profile)
        {
            StringBuilder output = new StringBuilder();
            int exitCode = 0;

            string exifArguments = profile == null
                ? Core.BuildExifToolArguments(path)
                : Rewrite.BuildExifToolArguments(path, profile);
            ToolResult exifResult = await ToolRunner.RunAsync(exifToolPath, exifArguments);
            if (exifResult.Output.Length > 0)
                output.AppendLine(exifResult.Output);
            if (exifResult.ExitCode != 0)
                exitCode = exifResult.ExitCode;

            List<string> mediaFiles = new List<string>();
            foreach (string file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
            {
                if (Core.IsFFmpegFile(file) && file.IndexOf(
                    ".evanesco-tmp",
                    StringComparison.OrdinalIgnoreCase) < 0)
                {
                    mediaFiles.Add(file);
                }
            }

            foreach (string file in mediaFiles)
            {
                ToolResult mediaResult = await StripMediaFileAsync(ffmpegPath, file, profile);
                output.AppendLine(mediaResult.Output);
                if (mediaResult.ExitCode != 0 && exitCode == 0)
                    exitCode = mediaResult.ExitCode;
            }

            int scrubbed = FileSystemScrub.ScrubTree(path);

            string verb = profile == null ? "remuxed" : "rewritten";
            output.AppendLine(
                "ffmpeg: " + mediaFiles.Count + " video/audio file(s) " + verb);
            output.AppendLine(
                "filesystem: " + scrubbed + " file(s) had Zone.Identifier and timestamps cleared");

            return new ToolResult(output.ToString().TrimEnd(), exitCode);
        }

        private static async Task<ToolResult> StripMediaFileAsync(
            string ffmpegPath,
            string path,
            RewriteProfile profile)
        {
            string tempPath = Core.BuildFFmpegTempPath(path);
            string arguments = profile == null
                ? Core.BuildFFmpegArguments(path, tempPath)
                : Rewrite.BuildFFmpegArguments(path, tempPath, profile);
            ToolResult result = await ToolRunner.RunAsync(ffmpegPath, arguments);

            bool replaced = false;
            if (result.ExitCode == 0
                && File.Exists(tempPath)
                && new FileInfo(tempPath).Length > 0)
            {
                File.Delete(path);
                File.Move(tempPath, path);
                replaced = true;
            }
            else if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }

            if (replaced)
            {
                string action = profile == null
                    ? "metadata removed (ffmpeg remux)"
                    : "metadata rewritten (ffmpeg remux)";
                return new ToolResult(path + ": " + action, 0);
            }

            string detail = result.Output.Length > 0
                ? Environment.NewLine + result.Output
                : "";
            return new ToolResult(
                path + ": ffmpeg failed, original left untouched" + detail,
                result.ExitCode != 0 ? result.ExitCode : 1);
        }
    }
}
