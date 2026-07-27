using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Evanesco
{
    // Reported while a run is in flight so the UI can show which file is being
    // worked on and how far into it ffmpeg has reached.
    internal sealed class ProcessProgress
    {
        public string FileName;
        public int FileIndex;
        public int FileCount;
        public int Percent;
    }

    internal static class Remover
    {
        // Single entry point. options.Profile == null means remove metadata;
        // a profile means remove it and stamp the profile in its place.
        public static async Task<ToolResult> ProcessAsync(
            string exifToolPath,
            string ffmpegPath,
            string ffprobePath,
            string qpdfPath,
            string path,
            CleanOptions options,
            IProgress<ProcessProgress> progress,
            CancellationToken cancellationToken)
        {
            if (options == null)
                options = new CleanOptions();

            options.ApplySafetyInterlock();

            // In copy mode the original is duplicated first and every later
            // step runs against the duplicate, so a failure part-way through
            // cannot leave the source half-processed.
            string target = path;
            string copyNote = "";
            if (options.Output == OutputMode.Copy)
            {
                if (Directory.Exists(path))
                {
                    target = Core.BuildCopyOutputDirectory(path);
                    Core.CopyTree(path, target);
                }
                else
                {
                    target = Core.BuildCopyOutputPath(path);
                    File.Copy(path, target, false);
                }

                copyNote = "Original untouched. Cleaned copy written to:"
                    + Environment.NewLine + target + Environment.NewLine;
            }

            ToolResult result = Directory.Exists(target)
                ? await ProcessDirectoryAsync(
                    exifToolPath, ffmpegPath, ffprobePath, qpdfPath, target, options,
                    progress, cancellationToken)
                : await ProcessFileAsync(
                    exifToolPath, ffmpegPath, ffprobePath, qpdfPath, target, options,
                    progress, cancellationToken);

            if (copyNote.Length == 0)
                return result;

            return new ToolResult(copyNote + result.Output, result.ExitCode);
        }

        private static async Task<ToolResult> ProcessFileAsync(
            string exifToolPath,
            string ffmpegPath,
            string ffprobePath,
            string qpdfPath,
            string path,
            CleanOptions options,
            IProgress<ProcessProgress> progress,
            CancellationToken cancellationToken)
        {
            ToolResult result;
            if (OfficeCleaner.IsOfficeFile(path))
            {
                // ExifTool can read Office properties but cannot write them, so
                // these are handled by rewriting the package directly.
                CleanResult office = OfficeCleaner.Clean(path, options);
                result = new ToolResult(office.Message, office.Succeeded ? 0 : 1);
            }
            else if (Core.IsFFmpegFile(path))
            {
                result = await StripMediaFileAsync(
                    ffmpegPath, ffprobePath, path, options,
                    progress, 0, 1, cancellationToken);
            }
            else
            {
                string arguments = options.Profile == null
                    ? Core.BuildExifToolArguments(path)
                    : Rewrite.BuildExifToolArguments(path, options.Profile);
                result = await ToolRunner.RunAsync(exifToolPath, arguments);

                if (options.NormalizeEncoderFingerprints && Core.IsJpegFile(path))
                {
                    ToolResult normalized = await NormalizeJpegAsync(ffmpegPath, path);
                    result = new ToolResult(
                        result.Output + Environment.NewLine + normalized.Output,
                        result.ExitCode != 0 ? result.ExitCode : normalized.ExitCode);
                }

                if (options.Documents != null
                    && options.Documents.RewritePdf
                    && Core.IsPdfFile(path))
                {
                    ToolResult rewritten = await RewritePdfAsync(qpdfPath, path);
                    result = new ToolResult(
                        result.Output + Environment.NewLine + rewritten.Output,
                        result.ExitCode != 0 ? result.ExitCode : rewritten.ExitCode);
                }
            }

            string finalPath = ScrubFileSystem(path, options);
            if (!string.Equals(finalPath, path, StringComparison.OrdinalIgnoreCase))
            {
                result = new ToolResult(
                    result.Output + Environment.NewLine
                    + "renamed to: " + Path.GetFileName(finalPath),
                    result.ExitCode);
            }

            if (!options.Verify)
                return result;

            List<Finding> findings = await VerifyAsync(
                exifToolPath, ffprobePath, finalPath, options);
            if (findings.Count == 0)
            {
                return new ToolResult(
                    result.Output + Environment.NewLine
                    + "Verification: nothing identifying found after cleaning.",
                    result.ExitCode);
            }

            return new ToolResult(
                result.Output + Environment.NewLine + Verifier.FormatReport(findings),
                result.ExitCode);
        }

        // qpdf rebuilds the document from its pages, which physically discards
        // the superseded objects ExifTool can only hide. On failure the file is
        // left exactly as ExifTool produced it rather than half-rewritten.
        private static async Task<ToolResult> RewritePdfAsync(string qpdfPath, string path)
        {
            string tempPath = Core.BuildFFmpegTempPath(path);
            ToolResult result = await ToolRunner.RunAsync(
                qpdfPath, Core.BuildQpdfArguments(path, tempPath));

            if (result.ExitCode == 0
                && File.Exists(tempPath)
                && new FileInfo(tempPath).Length > 0)
            {
                File.Delete(path);
                File.Move(tempPath, path);
                return new ToolResult(
                    path + ": PDF rebuilt, superseded metadata objects discarded", 0);
            }

            if (File.Exists(tempPath))
                File.Delete(tempPath);

            string detail = result.Output.Length > 0 ? " (" + result.Output.Trim() + ")" : "";
            return new ToolResult(
                path + ": PDF rebuild failed, file left as ExifTool produced it" + detail, 0);
        }

        private static async Task<ToolResult> NormalizeJpegAsync(string ffmpegPath, string path)
        {
            string tempPath = Core.BuildFFmpegTempPath(path);
            ToolResult result = await ToolRunner.RunAsync(
                ffmpegPath, Core.BuildJpegNormalizeArguments(path, tempPath));

            if (result.ExitCode == 0
                && File.Exists(tempPath)
                && new FileInfo(tempPath).Length > 0)
            {
                File.Delete(path);
                File.Move(tempPath, path);
                return new ToolResult(
                    path + ": quantization tables normalised (re-encoded)", 0);
            }

            if (File.Exists(tempPath))
                File.Delete(tempPath);

            return new ToolResult(
                path + ": quantization normalisation failed, image left as-is", 0);
        }

        // Re-reads the cleaned file and collects both what survived and the
        // limitations that apply to it.
        private static async Task<List<Finding>> VerifyAsync(
            string exifToolPath,
            string ffprobePath,
            string path,
            CleanOptions options)
        {
            List<Finding> findings = new List<Finding>();

            ToolResult scan = await ToolRunner.RunAsync(
                exifToolPath, Verifier.BuildVerifyArguments(path));
            findings.AddRange(Verifier.InterpretExifOutput(scan.Output));

            if (OfficeCleaner.IsOfficeFile(path))
                findings.AddRange(Verifier.VerifyOffice(path));

            if (Core.NeedsCodecProbe(path))
            {
                ToolResult probe = await ToolRunner.RunAsync(
                    ffprobePath, Encode.BuildFFprobeInfoArguments(path));
                MediaInfo info = Encode.ParseMediaInfo(probe.Output);
                findings.AddRange(Verifier.KnownLimitations(info, options.Encode));
            }

            return findings;
        }

        private static async Task<ToolResult> ProcessDirectoryAsync(
            string exifToolPath,
            string ffmpegPath,
            string ffprobePath,
            string qpdfPath,
            string path,
            CleanOptions options,
            IProgress<ProcessProgress> progress,
            CancellationToken cancellationToken)
        {
            StringBuilder output = new StringBuilder();
            int exitCode = 0;

            string exifArguments = options.Profile == null
                ? Core.BuildExifToolArguments(path)
                : Rewrite.BuildExifToolArguments(path, options.Profile);
            ToolResult exifResult = await ToolRunner.RunAsync(exifToolPath, exifArguments);
            if (exifResult.Output.Length > 0)
                output.AppendLine(exifResult.Output);
            if (exifResult.ExitCode != 0)
                exitCode = exifResult.ExitCode;

            List<string> mediaFiles = new List<string>();
            List<string> officeFiles = new List<string>();
            foreach (string file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
            {
                if (file.IndexOf(".evanesco-tmp", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                if (OfficeCleaner.IsOfficeFile(file))
                    officeFiles.Add(file);
                else if (Core.IsFFmpegFile(file))
                    mediaFiles.Add(file);
            }

            int officeCleaned = 0;
            foreach (string file in officeFiles)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                CleanResult office = OfficeCleaner.Clean(file, options);
                output.AppendLine(office.Message);
                if (office.Succeeded)
                    officeCleaned++;
                else if (exitCode == 0)
                    exitCode = 1;
            }

            bool cancelled = false;
            for (int index = 0; index < mediaFiles.Count; index++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }

                ToolResult mediaResult = await StripMediaFileAsync(
                    ffmpegPath, ffprobePath, mediaFiles[index], options,
                    progress, index, mediaFiles.Count, cancellationToken);
                output.AppendLine(mediaResult.Output);
                if (mediaResult.ExitCode != 0 && exitCode == 0)
                    exitCode = mediaResult.ExitCode;
            }

            int scrubbed = ScrubFileSystemTree(path, options);

            string verb = options.Profile == null ? "cleaned" : "rewritten";
            output.AppendLine(
                "ffmpeg: " + mediaFiles.Count + " video/audio file(s) " + verb);
            if (officeFiles.Count > 0)
            {
                output.AppendLine(
                    "office: " + officeCleaned + " of " + officeFiles.Count
                    + " document(s) cleaned");
            }
            output.AppendLine(
                "filesystem: " + scrubbed + " file(s) scrubbed");
            if (cancelled)
                output.AppendLine("Cancelled before all files were processed.");

            return new ToolResult(output.ToString().TrimEnd(), exitCode);
        }

        // Returns the file's path afterwards, which differs from the input when
        // the name has been neutralised. Renaming is done last so every earlier
        // step still works against a stable path.
        private static string ScrubFileSystem(string path, CleanOptions options)
        {
            if (options.FileSystem == null)
            {
                FileSystemScrub.Scrub(path);
                return path;
            }

            if (options.FileSystem.ClearAllAlternateStreams)
                FileSystemScrub.RemoveAlternateStreams(path);
            else if (options.FileSystem.ClearZoneIdentifier)
                FileSystemScrub.RemoveZoneIdentifier(path);

            if (options.FileSystem.ResetTimestamps)
                FileSystemScrub.ResetTimestamps(path);

            if (options.FileSystem.NeutralizeFileName)
                return FileSystemScrub.NeutralizeFileName(path);

            return path;
        }

        private static int ScrubFileSystemTree(string path, CleanOptions options)
        {
            int count = 0;
            foreach (string file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
            {
                if (file.IndexOf(".evanesco-tmp", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                ScrubFileSystem(file, options);
                count++;
            }

            return count;
        }

        private static async Task<ToolResult> StripMediaFileAsync(
            string ffmpegPath,
            string ffprobePath,
            string path,
            CleanOptions options,
            IProgress<ProcessProgress> progress,
            int fileIndex,
            int fileCount,
            CancellationToken cancellationToken)
        {
            EncodeOptions encode = options.Encode ?? new EncodeOptions();
            RewriteProfile profile = options.Profile;

            MediaInfo info = new MediaInfo();
            if (Core.NeedsCodecProbe(path))
            {
                ToolResult probe = await ToolRunner.RunAsync(
                    ffprobePath,
                    Encode.BuildFFprobeInfoArguments(path));
                info = Encode.ParseMediaInfo(probe.Output);
            }

            // Re-encoding only makes sense where there are pixels to re-encode;
            // audio-only files fall back to the lossless remux.
            bool reencode = encode.Tier != EncodeTier.Standard && info.HasVideo;

            string tempPath = Core.BuildFFmpegTempPath(path);
            ToolResult result;

            if (reencode)
            {
                string arguments = Encode.BuildFFmpegArguments(
                    path, tempPath, info, encode, profile);
                double total = info.DurationSeconds;
                string name = Path.GetFileName(path);
                result = await ToolRunner.RunWithProgressAsync(
                    ffmpegPath,
                    arguments,
                    delegate(string line)
                    {
                        if (progress == null)
                            return;

                        int percent;
                        if (Encode.IsProgressEnd(line))
                        {
                            percent = 100;
                        }
                        else
                        {
                            double seconds = Encode.ParseProgressSeconds(line);
                            if (seconds < 0)
                                return;

                            percent = Encode.ProgressPercent(seconds, total);
                        }

                        progress.Report(new ProcessProgress
                        {
                            FileName = name,
                            FileIndex = fileIndex,
                            FileCount = fileCount,
                            Percent = percent
                        });
                    },
                    cancellationToken);
            }
            else
            {
                // The SEI bitstream filter is codec-specific: NAL type 6 is user
                // data in H.264 but a picture slice in HEVC, so removing it
                // blindly would corrupt HEVC video.
                string arguments = profile == null
                    ? Core.BuildFFmpegArguments(path, tempPath, info.VideoCodec)
                    : Rewrite.BuildFFmpegArguments(path, tempPath, profile, info.VideoCodec);
                result = await ToolRunner.RunAsync(ffmpegPath, arguments);
            }

            bool replaced = false;
            if (result.ExitCode == 0
                && !cancellationToken.IsCancellationRequested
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
                    ? "metadata removed"
                    : "metadata rewritten";
                string how = reencode
                    ? " (ffmpeg re-encode, " + encode.Tier.ToString().ToLowerInvariant() + ")"
                    : " (ffmpeg remux)";
                return new ToolResult(path + ": " + action + how, 0);
            }

            if (cancellationToken.IsCancellationRequested)
                return new ToolResult(path + ": cancelled, original left untouched", -1);

            string detail = result.Output.Length > 0
                ? Environment.NewLine + result.Output
                : "";
            return new ToolResult(
                path + ": ffmpeg failed, original left untouched" + detail,
                result.ExitCode != 0 ? result.ExitCode : 1);
        }
    }
}
