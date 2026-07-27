using System;
using System.IO;
using System.IO.Compression;

namespace Evanesco
{
    internal sealed class ToolRuntime : IDisposable
    {
        private bool disposed;

        public string RuntimeDirectory { get; private set; }
        public string ExifToolPath { get; private set; }
        public string FFmpegPath { get; private set; }
        public string FFprobePath { get; private set; }
        public string QpdfPath { get; private set; }

        public ToolRuntime(Stream exifToolZip, Stream ffmpegZip, Stream qpdfZip)
            : this(exifToolZip, ffmpegZip, qpdfZip, GetDefaultRuntimeRoot())
        {
        }

        internal ToolRuntime(
            Stream exifToolZip, Stream ffmpegZip, Stream qpdfZip, string tempRoot)
        {
            if (exifToolZip == null)
                throw new ArgumentNullException("exifToolZip");
            if (ffmpegZip == null)
                throw new ArgumentNullException("ffmpegZip");
            if (qpdfZip == null)
                throw new ArgumentNullException("qpdfZip");
            if (string.IsNullOrWhiteSpace(tempRoot))
                throw new ArgumentException("Temp root is required.", "tempRoot");

            Directory.CreateDirectory(tempRoot);
            PurgeRetiredRuntimes();
            MoveStaleRuntimes(tempRoot);
            RuntimeDirectory = Path.Combine(tempRoot, "Evanesco-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(RuntimeDirectory);

            try
            {
                string exifToolDirectory = Path.Combine(RuntimeDirectory, "exiftool");
                string ffmpegDirectory = Path.Combine(RuntimeDirectory, "ffmpeg");
                string qpdfDirectory = Path.Combine(RuntimeDirectory, "qpdf");
                Extract(exifToolZip, exifToolDirectory);
                Extract(ffmpegZip, ffmpegDirectory);
                Extract(qpdfZip, qpdfDirectory);

                string[] exifTools = Directory.GetFiles(
                    exifToolDirectory,
                    "exiftool(-k).exe",
                    SearchOption.AllDirectories);
                if (exifTools.Length != 1)
                    throw new InvalidDataException("ExifTool ZIP must contain one exiftool(-k).exe.");

                ExifToolPath = Path.Combine(Path.GetDirectoryName(exifTools[0]), "exiftool.exe");
                File.Move(exifTools[0], ExifToolPath);

                string[] ffmpegTools = Directory.GetFiles(
                    ffmpegDirectory,
                    "ffmpeg.exe",
                    SearchOption.AllDirectories);
                if (ffmpegTools.Length != 1)
                    throw new InvalidDataException("FFmpeg ZIP must contain one ffmpeg.exe.");

                FFmpegPath = ffmpegTools[0];

                string[] ffprobeTools = Directory.GetFiles(
                    ffmpegDirectory,
                    "ffprobe.exe",
                    SearchOption.AllDirectories);
                if (ffprobeTools.Length != 1)
                    throw new InvalidDataException("FFmpeg ZIP must contain one ffprobe.exe.");

                FFprobePath = ffprobeTools[0];

                // qpdf.exe is a thin launcher; its DLLs must stay beside it, so
                // the whole package is extracted into one directory.
                string[] qpdfTools = Directory.GetFiles(
                    qpdfDirectory,
                    "qpdf.exe",
                    SearchOption.AllDirectories);
                if (qpdfTools.Length != 1)
                    throw new InvalidDataException("qpdf ZIP must contain one qpdf.exe.");

                QpdfPath = qpdfTools[0];
            }
            catch
            {
                Cleanup();
                throw;
            }
        }

        private static void Extract(Stream zipStream, string targetDirectory)
        {
            Directory.CreateDirectory(targetDirectory);
            string root = Path.GetFullPath(targetDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            using (ZipArchive archive = new ZipArchive(zipStream, ZipArchiveMode.Read, true))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    string destination = Path.GetFullPath(Path.Combine(targetDirectory, relative));
                    if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("ZIP entry escapes runtime directory.");

                    if (string.IsNullOrEmpty(entry.Name))
                    {
                        Directory.CreateDirectory(destination);
                        continue;
                    }

                    string parent = Path.GetDirectoryName(destination);
                    if (!string.IsNullOrEmpty(parent))
                        Directory.CreateDirectory(parent);

                    using (Stream input = entry.Open())
                    using (FileStream output = File.Create(destination))
                        input.CopyTo(output);
                }
            }
        }

        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            Cleanup();
        }

        private void Cleanup()
        {
            if (Directory.Exists(RuntimeDirectory))
            {
                try
                {
                    MoveToForDeletion(RuntimeDirectory);
                }
                catch (IOException)
                {
                    // Later startup retries stale runtime cleanup.
                }
                catch (UnauthorizedAccessException)
                {
                    // Later startup retries stale runtime cleanup.
                }
            }
        }

        // A runtime directory is moved rather than deleted on shutdown, because
        // antivirus or a lingering handle can still hold the extracted tools and
        // deletion would fail. Nothing used to empty the destination, so every
        // launch leaked its ~230 MB of tools permanently.
        //
        // Startup is the safe moment to finish the job: whatever is in there is
        // from an earlier run and no longer in use. Only directories this class
        // created are touched, so a misconfigured EVANESCO_FORDELETION_ROOT
        // cannot cause unrelated files to be removed.
        internal static int PurgeRetiredRuntimes()
        {
            string retiredRoot = GetForDeletionRoot();
            if (!Directory.Exists(retiredRoot))
                return 0;

            int purged = 0;
            foreach (string directory in Directory.GetDirectories(
                retiredRoot, "Evanesco-*", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    Directory.Delete(directory, true);
                    purged++;
                }
                catch (IOException)
                {
                    // Still locked. A later startup will collect it.
                }
                catch (UnauthorizedAccessException)
                {
                    // Read-only or access-denied; leave it rather than fail launch.
                }
            }

            return purged;
        }

        private static void MoveStaleRuntimes(string tempRoot)
        {
            foreach (string directory in Directory.GetDirectories(
                tempRoot,
                "Evanesco-*",
                SearchOption.TopDirectoryOnly))
            {
                try
                {
                    MoveToForDeletion(directory);
                }
                catch (IOException)
                {
                    // Skip locked runtime; another instance or antivirus may hold it.
                }
                catch (UnauthorizedAccessException)
                {
                    // Skip inaccessible runtime and continue launching.
                }
            }
        }

        private static void MoveToForDeletion(string directory)
        {
            string forDeletionRoot = GetForDeletionRoot();
            Directory.CreateDirectory(forDeletionRoot);
            string destination = Path.Combine(
                forDeletionRoot,
                Path.GetFileName(directory) + "-" + Guid.NewGuid().ToString("N"));
            Directory.Move(directory, destination);
        }

        internal static string GetDefaultRuntimeRoot()
        {
            string configured = Environment.GetEnvironmentVariable("EVANESCO_RUNTIME_ROOT");
            return string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(Path.GetTempPath(), "Evanesco")
                : configured;
        }

        private static string GetForDeletionRoot()
        {
            string configured = Environment.GetEnvironmentVariable("EVANESCO_FORDELETION_ROOT");
            return string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(Path.GetTempPath(), "Evanesco-retired")
                : configured;
        }
    }
}
