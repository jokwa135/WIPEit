using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace Evanesco
{
    // Office and OpenDocument files are ZIP archives of XML. ExifTool can read
    // their properties but cannot write them, so Evanesco previously skipped
    // them entirely -- leaving author, company, and edit history intact in some
    // of the leakiest files people share.
    //
    // Cleaning replaces the property parts with empty equivalents rather than
    // deleting them, so [Content_Types].xml and the relationship parts stay
    // valid and the document still opens.
    public static class OfficeCleaner
    {
        private static readonly string[] OoxmlExtensions = new string[]
        {
            "docx", "docm", "dotx", "dotm",
            "xlsx", "xlsm", "xltx", "xltm",
            "pptx", "pptm", "potx", "potm", "ppsx", "ppsm"
        };

        private static readonly string[] OdfExtensions = new string[]
        {
            "odt", "ods", "odp", "odg", "odf", "ott", "ots", "otp"
        };

        // Exposed so folder scans can tell ExifTool to skip these, since
        // Evanesco rewrites the packages itself.
        public static string[] AllExtensions()
        {
            List<string> all = new List<string>(OoxmlExtensions);
            all.AddRange(OdfExtensions);
            return all.ToArray();
        }

        internal const string CorePart = "docProps/core.xml";
        internal const string AppPart = "docProps/app.xml";
        internal const string CustomPart = "docProps/custom.xml";
        internal const string OdfMetaPart = "meta.xml";

        private const string EmptyCore =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + "<cp:coreProperties"
            + " xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\""
            + " xmlns:dc=\"http://purl.org/dc/elements/1.1/\""
            + " xmlns:dcterms=\"http://purl.org/dc/terms/\""
            + " xmlns:dcmitype=\"http://purl.org/dc/dcmitype/\""
            + " xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" />";

        private const string EmptyApp =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + "<Properties"
            + " xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\""
            + " xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\" />";

        private const string EmptyCustom =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + "<Properties"
            + " xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/custom-properties\""
            + " xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\" />";

        private const string EmptyOdfMeta =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n"
            + "<office:document-meta"
            + " xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\""
            + " office:version=\"1.2\"><office:meta /></office:document-meta>";

        public static bool IsOoxmlFile(string path)
        {
            return HasExtension(path, OoxmlExtensions);
        }

        public static bool IsOdfFile(string path)
        {
            return HasExtension(path, OdfExtensions);
        }

        public static bool IsOfficeFile(string path)
        {
            return IsOoxmlFile(path) || IsOdfFile(path);
        }

        private static bool HasExtension(string path, string[] candidates)
        {
            if (string.IsNullOrEmpty(path))
                return false;

            string extension = Path.GetExtension(path);
            if (string.IsNullOrEmpty(extension))
                return false;

            extension = extension.TrimStart('.').ToLowerInvariant();
            foreach (string candidate in candidates)
            {
                if (candidate == extension)
                    return true;
            }

            return false;
        }

        // Which parts get replaced, and with what, for a given container type.
        internal static string ReplacementFor(string entryName, bool odf)
        {
            if (odf)
                return entryName == OdfMetaPart ? EmptyOdfMeta : null;

            if (entryName == CorePart)
                return EmptyCore;
            if (entryName == AppPart)
                return EmptyApp;
            if (entryName == CustomPart)
                return EmptyCustom;

            return null;
        }

        // Reads the identifying fields before they are cleared so the report can
        // say what was actually there rather than just naming the part.
        internal static List<string> DescribeProperties(string xml)
        {
            List<string> described = new List<string>();
            if (string.IsNullOrEmpty(xml))
                return described;

            XDocument document;
            try
            {
                document = XDocument.Parse(xml);
            }
            catch (System.Xml.XmlException)
            {
                return described;
            }

            if (document.Root == null)
                return described;

            string[] interesting = new string[]
            {
                "creator", "lastModifiedBy", "lastPrinted", "revision",
                "Company", "Manager", "Template", "Application", "TotalTime",
                "initial-creator", "creation-date", "editing-cycles",
                "editing-duration", "generator"
            };

            foreach (XElement element in document.Root.Elements())
            {
                string name = element.Name.LocalName;
                string value = element.Value == null ? "" : element.Value.Trim();
                if (value.Length == 0)
                    continue;

                foreach (string key in interesting)
                {
                    if (string.Equals(name, key, StringComparison.OrdinalIgnoreCase))
                    {
                        described.Add(name + "=" + value);
                        break;
                    }
                }
            }

            return described;
        }

        public static CleanResult Clean(string path, CleanOptions options)
        {
            CleanResult result = new CleanResult(path);
            if (!File.Exists(path))
            {
                result.Succeeded = false;
                result.Message = "File does not exist.";
                return result;
            }

            if (options == null)
                options = new CleanOptions();

            DocumentOptions documents = options.Documents ?? new DocumentOptions();
            bool odf = IsOdfFile(path);
            string tempPath = Core.BuildOfficeTempPath(path);
            List<string> cleared = new List<string>();
            List<string> details = new List<string>();
            List<string> actions = new List<string>();

            OfficePackage package;
            try
            {
                package = OfficePackage.Load(path);
            }
            catch (InvalidDataException error)
            {
                result.Succeeded = false;
                result.Message = path + ": not a readable Office package (" + error.Message + ")";
                return result;
            }
            catch (IOException error)
            {
                result.Succeeded = false;
                result.Message = path + ": " + error.Message;
                return result;
            }

            // 1. Metadata: always, and never able to break the document.
            foreach (string name in package.Names)
            {
                string replacement = ReplacementFor(name, odf);
                if (replacement == null)
                    continue;

                foreach (string described in DescribeProperties(package.ReadText(name)))
                    details.Add(described);

                cleared.Add(name);
                package.Write(name, replacement);
            }

            // 2. Content-level sanitisation: only what was explicitly asked for.
            if (!odf)
            {
                try
                {
                    if (documents.RemoveComments)
                    {
                        int count = OfficeSanitizer.RemoveComments(package);
                        if (count > 0)
                            actions.Add("removed comments and their anchors");
                    }

                    if (documents.RemoveSpeakerNotes)
                    {
                        int count = OfficeSanitizer.RemoveSpeakerNotes(package);
                        if (count > 0)
                            actions.Add("removed " + count + " speaker notes slide(s)");
                    }

                    if (documents.AcceptTrackedChanges)
                    {
                        int count = OfficeSanitizer.AcceptTrackedChanges(package);
                        if (count > 0)
                            actions.Add("accepted tracked changes and cleared revision ids");
                    }

                    List<string> hidden = OfficeSanitizer.FindHiddenSheets(package);
                    if (hidden.Count > 0)
                    {
                        if (documents.RemoveHiddenSheets)
                        {
                            int count = OfficeSanitizer.RemoveHiddenSheets(package);
                            actions.Add("removed " + count + " hidden worksheet(s)");
                            result.Add("document", count + " hidden worksheet(s)",
                                FindingAction.RemovedOptIn,
                                "removed on request: " + string.Join(", ", hidden.ToArray()));
                        }
                        else
                        {
                            // Found but left alone -- removing these can break
                            // formulas that reference them.
                            result.Add("document", hidden.Count + " hidden worksheet(s)",
                                FindingAction.Reported,
                                "not removed; visible sheets may reference them: "
                                + string.Join(", ", hidden.ToArray()));
                        }
                    }
                }
                catch (System.Xml.XmlException error)
                {
                    result.Succeeded = false;
                    result.Message = path + ": document XML could not be processed ("
                        + error.Message + "); file left unchanged";
                    return result;
                }
            }

            try
            {
                package.Save(tempPath);
            }
            catch (IOException error)
            {
                SafeDelete(tempPath);
                result.Succeeded = false;
                result.Message = path + ": " + error.Message;
                return result;
            }

            // Only replace the original once a complete package exists on disk.
            File.Delete(path);
            File.Move(tempPath, path);

            result.Succeeded = true;
            if (cleared.Count == 0)
            {
                result.Message = path + ": no document properties present";
                result.Add("document", "document properties", FindingAction.Reported,
                    "package contained no property parts");
            }
            else
            {
                result.Message = path + ": document properties cleared ("
                    + string.Join(", ", cleared.ToArray()) + ")";
                result.Add("document", "document properties", FindingAction.Removed,
                    details.Count > 0
                        ? "cleared " + string.Join("; ", details.ToArray())
                        : "cleared " + string.Join(", ", cleared.ToArray()));
            }

            if (actions.Count > 0)
            {
                result.Message += Environment.NewLine + "  content: "
                    + string.Join("; ", actions.ToArray());
                result.Add("document", "content sanitisation",
                    FindingAction.RemovedOptIn, string.Join("; ", actions.ToArray()));
            }

            result.Add("document", "zip entry timestamps", FindingAction.Removed,
                "normalised to " + FileSystemScrub.NeutralTimestampUtc.ToString("yyyy-MM-dd"));

            return result;
        }

        // ZIP entry times are naive MS-DOS local timestamps with no timezone.
        // Writing a UTC instant would therefore store a different wall-clock
        // value on every machine, turning the "neutral" timestamp into a weak
        // timezone fingerprint. Offsetting by the local zone makes the stored
        // value identical everywhere.
        internal static DateTimeOffset NeutralEntryTimestamp()
        {
            DateTime neutral = DateTime.SpecifyKind(
                FileSystemScrub.NeutralTimestampUtc, DateTimeKind.Unspecified);
            return new DateTimeOffset(neutral, TimeZoneInfo.Local.GetUtcOffset(neutral));
        }

        private static void SafeDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (IOException)
            {
                // Leave the temp file behind rather than masking the real error.
            }
        }
    }
}
