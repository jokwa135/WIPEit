using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Evanesco
{
    // Re-reads a file after cleaning and reports what is still there.
    //
    // A privacy tool that only prints "done" is asking to be trusted. This
    // exists so the app can show evidence instead: what came out, what stayed,
    // and -- for the things Evanesco cannot reach -- why.
    public static class Verifier
    {
        // Groups that carry authored or captured identity rather than the
        // structural facts a decoder needs.
        private static readonly string[] IdentifyingGroups = new string[]
        {
            "EXIF", "GPS", "XMP", "IPTC", "ItemList", "UserData", "Keys",
            "MakerNotes", "Photoshop", "PDF", "ICC-header", "Adobe"
        };

        // Names worth flagging wherever they appear, including inside groups
        // that are otherwise structural.
        private static readonly string[] IdentifyingNames = new string[]
        {
            "Make", "Model", "Software", "Artist", "Creator", "Author",
            "Copyright", "Owner", "SerialNumber", "LensSerialNumber",
            "BodySerialNumber", "HostComputer", "UserComment", "Description",
            "Title", "Subject", "Keywords", "Comment", "Producer", "Company",
            "Manager", "LastModifiedBy", "Location", "GPSPosition"
        };

        // Structural or derived readings that are not metadata and would only
        // add noise to a report.
        private static readonly string[] IgnoredGroups = new string[]
        {
            "ExifTool", "System", "File", "Composite"
        };

        public static string BuildVerifyArguments(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Path is required.", "path");

            return "-api LargeFileSupport=1 -a -G1 -s " + Core.QuoteWindowsArgument(path);
        }

        // exiftool -G1 -s prints "[Group] TagName : Value" per line.
        internal static bool TryParseLine(
            string line, out string group, out string tag, out string value)
        {
            group = null;
            tag = null;
            value = null;
            if (string.IsNullOrEmpty(line))
                return false;

            int open = line.IndexOf('[');
            int close = line.IndexOf(']');
            if (open < 0 || close <= open)
                return false;

            int colon = line.IndexOf(':', close);
            if (colon < 0)
                return false;

            group = line.Substring(open + 1, close - open - 1).Trim();
            tag = line.Substring(close + 1, colon - close - 1).Trim();
            value = line.Substring(colon + 1).Trim();
            return group.Length > 0 && tag.Length > 0;
        }

        private static bool Matches(string candidate, string[] set)
        {
            foreach (string entry in set)
            {
                if (string.Equals(candidate, entry, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static bool GroupStartsWith(string group, string[] set)
        {
            foreach (string entry in set)
            {
                if (group.StartsWith(entry, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        // A zeroed QuickTime date is the cleaned state, not a leftover.
        internal static bool IsClearedValue(string value)
        {
            if (string.IsNullOrEmpty(value))
                return true;

            string trimmed = value.Trim();
            return trimmed == "0000:00:00 00:00:00"
                || trimmed == "0000:00:00"
                || trimmed == "-"
                || trimmed.Length == 0;
        }

        public static List<Finding> InterpretExifOutput(string output)
        {
            List<Finding> findings = new List<Finding>();
            if (string.IsNullOrEmpty(output))
                return findings;

            string[] lines = output.Split(
                new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (string line in lines)
            {
                string group, tag, value;
                if (!TryParseLine(line, out group, out tag, out value))
                    continue;

                if (GroupStartsWith(group, IgnoredGroups))
                    continue;
                if (IsClearedValue(value))
                    continue;

                bool byGroup = GroupStartsWith(group, IdentifyingGroups);
                bool byName = Matches(tag, IdentifyingNames);
                if (!byGroup && !byName)
                    continue;

                findings.Add(new Finding(
                    "metadata",
                    group + ":" + tag,
                    FindingAction.Failed,
                    "still present after cleaning, value: " + Truncate(value, 60)));
            }

            return findings;
        }

        private static string Truncate(string value, int max)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= max)
                return value;

            return value.Substring(0, max) + "...";
        }

        // Limitations Evanesco knows about in advance. Surfacing these at the
        // moment they apply is more useful than a line buried in a README.
        public static List<Finding> KnownLimitations(MediaInfo info, EncodeOptions encode)
        {
            List<Finding> findings = new List<Finding>();
            if (info == null || !info.HasVideo)
                return findings;

            bool reencoded = encode != null && encode.Tier != EncodeTier.Standard;

            if (info.VideoCodec == "hevc" && !reencoded)
            {
                findings.Add(new Finding(
                    "bitstream",
                    "HEVC encoder SEI",
                    FindingAction.Reported,
                    "stored in hvcC extradata, which stream copy cannot rewrite. "
                    + "Use the Deep or Maximum level to replace it."));
            }

            findings.Add(new Finding(
                "content",
                "camera sensor fingerprint (PRNU)",
                FindingAction.Reported,
                reencoded && encode.Tier == EncodeTier.Maximum
                    ? "reduced by denoising and downscaling, but not removed"
                    : "not affected; only the Maximum level reduces it"));

            findings.Add(new Finding(
                "content",
                "visible content and robust watermarks",
                FindingAction.Reported,
                "burned-in text and forensic watermarks survive every level"));

            return findings;
        }

        public static List<Finding> VerifyOffice(string path)
        {
            List<Finding> findings = new List<Finding>();
            if (!File.Exists(path))
                return findings;

            try
            {
                using (FileStream stream = File.OpenRead(path))
                using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        bool odf = entry.FullName == OfficeCleaner.OdfMetaPart;
                        if (OfficeCleaner.ReplacementFor(entry.FullName, odf) == null)
                            continue;

                        string xml;
                        using (StreamReader reader = new StreamReader(entry.Open(), Encoding.UTF8))
                            xml = reader.ReadToEnd();

                        List<string> remaining = OfficeCleaner.DescribeProperties(xml);
                        foreach (string item in remaining)
                        {
                            findings.Add(new Finding(
                                "document",
                                entry.FullName,
                                FindingAction.Failed,
                                "property survived cleaning: " + item));
                        }
                    }
                }
            }
            catch (InvalidDataException)
            {
                findings.Add(new Finding(
                    "document", path, FindingAction.Failed,
                    "could not reopen package for verification"));
            }

            return findings;
        }

        // Renders findings for the output pane. Ordered so problems are read
        // first and acknowledged limits last.
        public static string FormatReport(List<Finding> findings)
        {
            if (findings == null || findings.Count == 0)
                return "Verification: nothing identifying found after cleaning.";

            StringBuilder report = new StringBuilder();
            report.AppendLine("--- Verification ---");

            int failures = AppendSection(
                report, findings, FindingAction.Failed, "STILL PRESENT");
            AppendSection(report, findings, FindingAction.Reported, "FOUND, NOT REMOVED");
            AppendSection(report, findings, FindingAction.RemovedOptIn, "REMOVED (you enabled)");

            if (failures == 0)
                report.AppendLine("No identifying metadata remained.");

            return report.ToString().TrimEnd();
        }

        private static int AppendSection(
            StringBuilder report, List<Finding> findings, FindingAction action, string heading)
        {
            int count = 0;
            foreach (Finding finding in findings)
            {
                if (finding.Action != action)
                    continue;

                if (count == 0)
                    report.AppendLine(heading + ":");

                count++;
                report.AppendLine("  - " + finding.Item + " — " + finding.Detail);
            }

            return count;
        }
    }
}
