using System;
using System.IO;
using System.IO.Compression;

namespace Evanesco
{
    internal sealed class ExifToolRuntime : IDisposable
    {
        private bool disposed;

        public string RuntimeDirectory { get; private set; }
        public string ExecutablePath { get; private set; }

        public ExifToolRuntime(Stream zipStream)
            : this(zipStream, GetDefaultRuntimeRoot())
        {
        }

        internal ExifToolRuntime(Stream zipStream, string tempRoot)
        {
            if (zipStream == null)
                throw new ArgumentNullException("zipStream");
            if (string.IsNullOrWhiteSpace(tempRoot))
                throw new ArgumentException("Temp root is required.", "tempRoot");

            Directory.CreateDirectory(tempRoot);
            MoveStaleRuntimes(tempRoot);
            RuntimeDirectory = Path.Combine(tempRoot, "Evanesco-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(RuntimeDirectory);

            try
            {
                Extract(zipStream);

                string[] tools = Directory.GetFiles(
                    RuntimeDirectory,
                    "exiftool(-k).exe",
                    SearchOption.AllDirectories);
                if (tools.Length != 1)
                    throw new InvalidDataException("ZIP must contain one exiftool(-k).exe.");

                ExecutablePath = Path.Combine(Path.GetDirectoryName(tools[0]), "exiftool.exe");
                File.Move(tools[0], ExecutablePath);
            }
            catch
            {
                Cleanup();
                throw;
            }
        }

        private void Extract(Stream zipStream)
        {
            string root = Path.GetFullPath(RuntimeDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            using (ZipArchive archive = new ZipArchive(zipStream, ZipArchiveMode.Read, true))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    string destination = Path.GetFullPath(Path.Combine(RuntimeDirectory, relative));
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
