using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Evanesco
{
    // Metadata that lives beside a file in NTFS rather than inside its bytes:
    // the "downloaded from" Zone.Identifier stream and the filesystem
    // created/modified/accessed timestamps.
    internal static class FileSystemScrub
    {
        internal static readonly DateTime NeutralTimestampUtc =
            new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool DeleteFileW(string lpFileName);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Win32FindStreamData
        {
            public long StreamSize;

            // MAX_PATH plus room for the stream name and type suffix.
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 296)]
            public string StreamName;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr FindFirstStreamW(
            string fileName, int infoLevel, out Win32FindStreamData data, uint flags);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool FindNextStreamW(
            IntPtr handle, out Win32FindStreamData data);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FindClose(IntPtr handle);

        private static readonly IntPtr InvalidHandle = new IntPtr(-1);

        // Stream names arrive as ":Name:$DATA". The unnamed default stream is
        // "::$DATA" and holds the file's actual contents -- deleting it would
        // empty the file, so it is always skipped.
        internal static string ParseStreamName(string raw)
        {
            if (string.IsNullOrEmpty(raw) || raw[0] != ':')
                return null;

            int end = raw.IndexOf(':', 1);
            string name = end < 0
                ? raw.Substring(1)
                : raw.Substring(1, end - 1);

            return name.Length == 0 ? null : name;
        }

        // Zone.Identifier is the well-known one, but NTFS files can carry
        // arbitrary named streams -- editor backups, sync-tool state, tagging
        // data -- and they travel with the file on an NTFS-to-NTFS copy.
        public static List<string> ListAlternateStreams(string path)
        {
            List<string> streams = new List<string>();
            Win32FindStreamData data;
            IntPtr handle = FindFirstStreamW(path, 0, out data, 0);
            if (handle == InvalidHandle)
                return streams;

            try
            {
                do
                {
                    string name = ParseStreamName(data.StreamName);
                    if (name != null)
                        streams.Add(name);
                }
                while (FindNextStreamW(handle, out data));
            }
            finally
            {
                FindClose(handle);
            }

            return streams;
        }

        public static int RemoveAlternateStreams(string path)
        {
            int removed = 0;
            foreach (string name in ListAlternateStreams(path))
            {
                try
                {
                    if (DeleteFileW(path + ":" + name))
                        removed++;
                }
                catch (IOException)
                {
                    // A locked stream is left rather than failing the run.
                }
            }

            return removed;
        }

        // Filenames leak as reliably as metadata does -- IMG_4021.jpg names the
        // camera convention, Q3_Budget_JSmith_FINAL.xlsx names a person. The
        // replacement is random rather than sequential so a batch does not
        // reveal its own ordering.
        public static string BuildNeutralName(string path, Func<string> tokenSource)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Path is required.", "path");

            string directory = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(directory))
                directory = ".";

            string extension = Path.GetExtension(path);
            string candidate;
            do
            {
                candidate = Path.Combine(directory, tokenSource() + extension);
            }
            while (File.Exists(candidate) || Directory.Exists(candidate));

            return candidate;
        }

        public static string NeutralizeFileName(string path)
        {
            string destination = BuildNeutralName(
                path,
                delegate { return Guid.NewGuid().ToString("N").Substring(0, 12); });

            try
            {
                File.Move(path, destination);
                return destination;
            }
            catch (IOException)
            {
                return path;
            }
            catch (UnauthorizedAccessException)
            {
                return path;
            }
        }

        public static bool RemoveZoneIdentifier(string path)
        {
            try
            {
                return DeleteFileW(path + ":Zone.Identifier");
            }
            catch
            {
                return false;
            }
        }

        public static void ResetTimestamps(string path)
        {
            try
            {
                File.SetCreationTimeUtc(path, NeutralTimestampUtc);
                File.SetLastWriteTimeUtc(path, NeutralTimestampUtc);
                File.SetLastAccessTimeUtc(path, NeutralTimestampUtc);
            }
            catch (IOException)
            {
                // Leave timestamps as-is if the file is briefly locked.
            }
            catch (UnauthorizedAccessException)
            {
                // Read-only or access-denied files keep their timestamps.
            }
        }

        public static void Scrub(string path)
        {
            RemoveZoneIdentifier(path);
            ResetTimestamps(path);
        }

        public static int ScrubTree(string directory)
        {
            int count = 0;
            foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
            {
                if (file.IndexOf(".evanesco-tmp", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                Scrub(file);
                count++;
            }

            return count;
        }
    }
}
