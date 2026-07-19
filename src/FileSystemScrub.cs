using System;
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
