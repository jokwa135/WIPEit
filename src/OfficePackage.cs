using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace Evanesco
{
    // An Office/OpenDocument package held in memory so transformations can span
    // several parts at once.
    //
    // Removing a comment is not one edit: the comment part goes, the inline
    // references in the document body go, the relationship entry goes, and the
    // content-type override goes. Miss any of those and the file either still
    // leaks or stops opening. Streaming entry-by-entry cannot do that, which is
    // why the package is materialised first.
    public sealed class OfficePackage
    {
        public static readonly XNamespace ContentTypes =
            "http://schemas.openxmlformats.org/package/2006/content-types";
        public static readonly XNamespace Relationships =
            "http://schemas.openxmlformats.org/package/2006/relationships";
        public static readonly XNamespace OfficeRelationships =
            "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        public static readonly XNamespace Word =
            "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        public static readonly XNamespace Presentation =
            "http://schemas.openxmlformats.org/presentationml/2006/main";
        public static readonly XNamespace Spreadsheet =
            "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

        private readonly List<string> order = new List<string>();
        private readonly Dictionary<string, byte[]> entries =
            new Dictionary<string, byte[]>(StringComparer.Ordinal);

        public IEnumerable<string> Names
        {
            get { return new List<string>(order); }
        }

        public bool Contains(string name)
        {
            return entries.ContainsKey(name);
        }

        public byte[] Read(string name)
        {
            byte[] value;
            return entries.TryGetValue(name, out value) ? value : null;
        }

        public string ReadText(string name)
        {
            byte[] value = Read(name);
            return value == null ? null : new UTF8Encoding(false).GetString(StripBom(value));
        }

        public void Write(string name, string text)
        {
            if (!entries.ContainsKey(name))
                order.Add(name);

            entries[name] = new UTF8Encoding(false).GetBytes(text);
        }

        public bool Remove(string name)
        {
            if (!entries.Remove(name))
                return false;

            order.Remove(name);
            return true;
        }

        private static byte[] StripBom(byte[] value)
        {
            if (value.Length >= 3 && value[0] == 0xEF && value[1] == 0xBB && value[2] == 0xBF)
            {
                byte[] trimmed = new byte[value.Length - 3];
                Array.Copy(value, 3, trimmed, 0, trimmed.Length);
                return trimmed;
            }

            return value;
        }

        public static OfficePackage Load(string path)
        {
            OfficePackage package = new OfficePackage();
            using (FileStream stream = File.OpenRead(path))
            using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    // Directory placeholders have no name and no content.
                    if (string.IsNullOrEmpty(entry.Name))
                        continue;

                    using (Stream input = entry.Open())
                    using (MemoryStream buffer = new MemoryStream())
                    {
                        input.CopyTo(buffer);
                        package.order.Add(entry.FullName);
                        package.entries[entry.FullName] = buffer.ToArray();
                    }
                }
            }

            return package;
        }

        public void Save(string path)
        {
            using (FileStream stream = File.Create(path))
            using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (string name in order)
                {
                    ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                    entry.LastWriteTime = OfficeCleaner.NeutralEntryTimestamp();
                    byte[] content = entries[name];
                    using (Stream output = entry.Open())
                        output.Write(content, 0, content.Length);
                }
            }
        }

        public XDocument LoadXml(string name)
        {
            string text = ReadText(name);
            if (string.IsNullOrEmpty(text))
                return null;

            try
            {
                return XDocument.Parse(text, LoadOptions.PreserveWhitespace);
            }
            catch (System.Xml.XmlException)
            {
                return null;
            }
        }

        public void SaveXml(string name, XDocument document)
        {
            // Office is strict about the declaration; SaveOptions.DisableFormatting
            // keeps whitespace-significant runs intact.
            StringBuilder builder = new StringBuilder();
            builder.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n");
            builder.Append(document.ToString(SaveOptions.DisableFormatting));
            Write(name, builder.ToString());
        }

        // --- relationship and content-type bookkeeping ---

        public static string RelsPathFor(string partName)
        {
            int slash = partName.LastIndexOf('/');
            string directory = slash < 0 ? "" : partName.Substring(0, slash + 1);
            string file = slash < 0 ? partName : partName.Substring(slash + 1);
            return directory + "_rels/" + file + ".rels";
        }

        // Relationship targets are relative to the owning part's directory.
        public static string ResolveTarget(string ownerPart, string target)
        {
            if (string.IsNullOrEmpty(target))
                return null;
            if (target.StartsWith("/", StringComparison.Ordinal))
                return target.Substring(1);

            int slash = ownerPart.LastIndexOf('/');
            string directory = slash < 0 ? "" : ownerPart.Substring(0, slash + 1);
            string combined = directory + target;

            // Collapse any "../" segments so the result matches a ZIP entry name.
            List<string> parts = new List<string>();
            foreach (string segment in combined.Split('/'))
            {
                if (segment == "." || segment.Length == 0)
                    continue;
                if (segment == ".." && parts.Count > 0)
                {
                    parts.RemoveAt(parts.Count - 1);
                    continue;
                }

                parts.Add(segment);
            }

            return string.Join("/", parts.ToArray());
        }

        // Drops relationship entries whose resolved target is one of the removed
        // parts, and returns the relationship ids that were dropped so callers
        // can clear matching references in the body.
        public List<string> RemoveRelationshipsTo(string ownerPart, List<string> removedParts)
        {
            List<string> ids = new List<string>();
            string relsPath = RelsPathFor(ownerPart);
            XDocument rels = LoadXml(relsPath);
            if (rels == null || rels.Root == null)
                return ids;

            List<XElement> doomed = new List<XElement>();
            foreach (XElement relationship in rels.Root.Elements(Relationships + "Relationship"))
            {
                XAttribute target = relationship.Attribute("Target");
                if (target == null)
                    continue;

                string resolved = ResolveTarget(ownerPart, target.Value);
                foreach (string removed in removedParts)
                {
                    if (string.Equals(resolved, removed, StringComparison.OrdinalIgnoreCase))
                    {
                        XAttribute id = relationship.Attribute("Id");
                        if (id != null)
                            ids.Add(id.Value);

                        doomed.Add(relationship);
                        break;
                    }
                }
            }

            foreach (XElement relationship in doomed)
                relationship.Remove();

            if (doomed.Count > 0)
                SaveXml(relsPath, rels);

            return ids;
        }

        public void RemoveContentTypeOverrides(List<string> removedParts)
        {
            XDocument types = LoadXml("[Content_Types].xml");
            if (types == null || types.Root == null)
                return;

            List<XElement> doomed = new List<XElement>();
            foreach (XElement over in types.Root.Elements(ContentTypes + "Override"))
            {
                XAttribute partName = over.Attribute("PartName");
                if (partName == null)
                    continue;

                string trimmed = partName.Value.TrimStart('/');
                foreach (string removed in removedParts)
                {
                    if (string.Equals(trimmed, removed, StringComparison.OrdinalIgnoreCase))
                    {
                        doomed.Add(over);
                        break;
                    }
                }
            }

            foreach (XElement over in doomed)
                over.Remove();

            if (doomed.Count > 0)
                SaveXml("[Content_Types].xml", types);
        }

        // Removes a set of parts along with their own .rels files, the
        // relationship entries pointing at them, and their content-type
        // overrides. Returns the relationship ids that were dropped.
        public List<string> RemoveParts(string ownerPart, List<string> parts)
        {
            List<string> actuallyRemoved = new List<string>();
            foreach (string part in parts)
            {
                if (Remove(part))
                    actuallyRemoved.Add(part);

                Remove(RelsPathFor(part));
            }

            if (actuallyRemoved.Count == 0)
                return new List<string>();

            List<string> ids = RemoveRelationshipsTo(ownerPart, actuallyRemoved);
            RemoveContentTypeOverrides(actuallyRemoved);
            return ids;
        }
    }
}
