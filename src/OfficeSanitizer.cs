using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Evanesco
{
    // Content-level cleaning: the things that leak as badly as metadata but are
    // not metadata. Each operation is deliberately narrow and reports what it
    // did, because these edit the document rather than its labels.
    public static class OfficeSanitizer
    {
        private static readonly XNamespace W = OfficePackage.Word;
        private static readonly XNamespace P = OfficePackage.Presentation;
        private static readonly XNamespace S = OfficePackage.Spreadsheet;
        private static readonly XNamespace R = OfficePackage.OfficeRelationships;

        // Parts whose body may carry tracked changes or comment anchors.
        private static List<string> BodyParts(OfficePackage package)
        {
            List<string> parts = new List<string>();
            foreach (string name in package.Names)
            {
                if (!name.StartsWith("word/", StringComparison.Ordinal))
                    continue;
                if (!name.EndsWith(".xml", StringComparison.Ordinal))
                    continue;

                string leaf = name.Substring(5);
                if (leaf == "document.xml"
                    || leaf.StartsWith("header", StringComparison.Ordinal)
                    || leaf.StartsWith("footer", StringComparison.Ordinal)
                    || leaf == "footnotes.xml"
                    || leaf == "endnotes.xml")
                {
                    parts.Add(name);
                }
            }

            return parts;
        }

        // --- Comments ---

        private static readonly string[] CommentParts = new string[]
        {
            "word/comments.xml",
            "word/commentsExtended.xml",
            "word/commentsIds.xml",
            "word/commentsExtensible.xml"
        };

        public static int RemoveComments(OfficePackage package)
        {
            int removed = 0;

            List<string> present = new List<string>();
            foreach (string part in CommentParts)
            {
                if (package.Contains(part))
                    present.Add(part);
            }

            // Anchors must go even when the comment parts are already absent,
            // otherwise Word reports a corrupt document.
            foreach (string body in BodyParts(package))
            {
                XDocument document = package.LoadXml(body);
                if (document == null || document.Root == null)
                    continue;

                List<XElement> doomed = new List<XElement>();

                foreach (XElement element in document.Root.Descendants().ToList())
                {
                    string local = element.Name.LocalName;
                    if (element.Name.Namespace != W)
                        continue;

                    if (local == "commentRangeStart" || local == "commentRangeEnd")
                    {
                        doomed.Add(element);
                        continue;
                    }

                    // The reference sits inside a run; dropping the reference
                    // alone leaves an empty styled run behind, so the run goes.
                    if (local == "commentReference")
                    {
                        XElement run = element.Parent;
                        doomed.Add(run != null && run.Name == W + "r" ? run : element);
                    }
                }

                if (doomed.Count == 0)
                    continue;

                foreach (XElement element in doomed)
                {
                    if (element.Parent != null)
                        element.Remove();
                }

                removed += doomed.Count;
                package.SaveXml(body, document);
            }

            if (present.Count > 0)
            {
                package.RemoveParts("word/document.xml", present);
                removed += present.Count;
            }

            return removed;
        }

        // --- Speaker notes ---

        public static int RemoveSpeakerNotes(OfficePackage package)
        {
            List<string> notes = new List<string>();
            foreach (string name in package.Names)
            {
                if (name.StartsWith("ppt/notesSlides/", StringComparison.Ordinal)
                    && name.EndsWith(".xml", StringComparison.Ordinal))
                {
                    notes.Add(name);
                }
            }

            if (notes.Count == 0)
                return 0;

            // Each slide owns the relationship to its own notes part, so the
            // references are cleared slide by slide rather than centrally.
            foreach (string name in package.Names)
            {
                if (!name.StartsWith("ppt/slides/", StringComparison.Ordinal)
                    || !name.EndsWith(".xml", StringComparison.Ordinal))
                {
                    continue;
                }

                package.RemoveRelationshipsTo(name, notes);
            }

            foreach (string note in notes)
            {
                package.Remove(note);
                package.Remove(OfficePackage.RelsPathFor(note));
            }

            package.RemoveContentTypeOverrides(notes);
            return notes.Count;
        }

        // --- Tracked changes ---

        // Revision records that live inside property elements and only describe
        // what an earlier version looked like.
        private static readonly string[] ChangeRecords = new string[]
        {
            "rPrChange", "pPrChange", "tblPrChange", "tblPrExChange",
            "tcPrChange", "trPrChange", "sectPrChange", "tblGridChange",
            "cellIns", "cellDel", "cellMerge", "customXmlInsRangeStart",
            "customXmlInsRangeEnd", "customXmlDelRangeStart", "customXmlDelRangeEnd",
            "moveFromRangeStart", "moveFromRangeEnd",
            "moveToRangeStart", "moveToRangeEnd"
        };

        public static int AcceptTrackedChanges(OfficePackage package)
        {
            int applied = 0;

            foreach (string body in BodyParts(package))
            {
                XDocument document = package.LoadXml(body);
                if (document == null || document.Root == null)
                    continue;

                int before = applied;

                // Deletions: the content was removed by the author, so accepting
                // means discarding it entirely.
                foreach (XElement deleted in document.Root
                    .Descendants(W + "del").ToList())
                {
                    if (deleted.Parent == null)
                        continue;

                    deleted.Remove();
                    applied++;
                }

                foreach (XElement moved in document.Root
                    .Descendants(W + "moveFrom").ToList())
                {
                    if (moved.Parent == null)
                        continue;

                    moved.Remove();
                    applied++;
                }

                // Insertions: the content stays, only the revision wrapper goes.
                foreach (XElement inserted in document.Root
                    .Descendants(W + "ins").ToList())
                {
                    if (inserted.Parent == null)
                        continue;

                    inserted.ReplaceWith(inserted.Nodes());
                    applied++;
                }

                foreach (XElement moved in document.Root
                    .Descendants(W + "moveTo").ToList())
                {
                    if (moved.Parent == null)
                        continue;

                    moved.ReplaceWith(moved.Nodes());
                    applied++;
                }

                foreach (string record in ChangeRecords)
                {
                    foreach (XElement element in document.Root
                        .Descendants(W + record).ToList())
                    {
                        if (element.Parent == null)
                            continue;

                        element.Remove();
                        applied++;
                    }
                }

                if (applied != before)
                    package.SaveXml(body, document);
            }

            // rsids fingerprint individual editing sessions and are pure
            // revision bookkeeping, so they go with the tracked changes.
            applied += RemoveRevisionIds(package);
            return applied;
        }

        private static int RemoveRevisionIds(OfficePackage package)
        {
            int removed = 0;
            List<string> targets = new List<string>(BodyParts(package));
            if (package.Contains("word/settings.xml"))
                targets.Add("word/settings.xml");

            foreach (string part in targets)
            {
                XDocument document = package.LoadXml(part);
                if (document == null || document.Root == null)
                    continue;

                int before = removed;

                foreach (XElement rsids in document.Root
                    .Descendants(W + "rsids").ToList())
                {
                    rsids.Remove();
                    removed++;
                }

                foreach (XElement element in document.Root.DescendantsAndSelf().ToList())
                {
                    List<XAttribute> doomed = new List<XAttribute>();
                    foreach (XAttribute attribute in element.Attributes())
                    {
                        if (attribute.Name.Namespace == W
                            && attribute.Name.LocalName.StartsWith(
                                "rsid", StringComparison.Ordinal))
                        {
                            doomed.Add(attribute);
                        }
                    }

                    foreach (XAttribute attribute in doomed)
                    {
                        attribute.Remove();
                        removed++;
                    }
                }

                if (removed != before)
                    package.SaveXml(part, document);
            }

            return removed;
        }

        // --- Hidden worksheets (destructive) ---

        public static int RemoveHiddenSheets(OfficePackage package)
        {
            const string workbookPart = "xl/workbook.xml";
            XDocument workbook = package.LoadXml(workbookPart);
            if (workbook == null || workbook.Root == null)
                return 0;

            XElement sheets = workbook.Root.Element(S + "sheets");
            if (sheets == null)
                return 0;

            XDocument rels = package.LoadXml(OfficePackage.RelsPathFor(workbookPart));
            Dictionary<string, string> targets = new Dictionary<string, string>(
                StringComparer.Ordinal);
            if (rels != null && rels.Root != null)
            {
                foreach (XElement relationship in rels.Root
                    .Elements(OfficePackage.Relationships + "Relationship"))
                {
                    XAttribute id = relationship.Attribute("Id");
                    XAttribute target = relationship.Attribute("Target");
                    if (id != null && target != null)
                    {
                        targets[id.Value] =
                            OfficePackage.ResolveTarget(workbookPart, target.Value);
                    }
                }
            }

            List<XElement> doomed = new List<XElement>();
            List<string> doomedParts = new List<string>();

            foreach (XElement sheet in sheets.Elements(S + "sheet"))
            {
                XAttribute state = sheet.Attribute("state");
                if (state == null)
                    continue;
                if (state.Value != "hidden" && state.Value != "veryHidden")
                    continue;

                doomed.Add(sheet);

                XAttribute id = sheet.Attribute(R + "id");
                string part;
                if (id != null && targets.TryGetValue(id.Value, out part))
                    doomedParts.Add(part);
            }

            if (doomed.Count == 0)
                return 0;

            foreach (XElement sheet in doomed)
                sheet.Remove();

            package.SaveXml(workbookPart, workbook);
            if (doomedParts.Count > 0)
                package.RemoveParts(workbookPart, doomedParts);

            return doomed.Count;
        }

        // Reports hidden sheets without touching them, for the case where the
        // user has not opted into the destructive removal.
        public static List<string> FindHiddenSheets(OfficePackage package)
        {
            List<string> names = new List<string>();
            XDocument workbook = package.LoadXml("xl/workbook.xml");
            if (workbook == null || workbook.Root == null)
                return names;

            XElement sheets = workbook.Root.Element(S + "sheets");
            if (sheets == null)
                return names;

            foreach (XElement sheet in sheets.Elements(S + "sheet"))
            {
                XAttribute state = sheet.Attribute("state");
                if (state == null)
                    continue;
                if (state.Value != "hidden" && state.Value != "veryHidden")
                    continue;

                XAttribute name = sheet.Attribute("name");
                names.Add(name == null ? "(unnamed)" : name.Value);
            }

            return names;
        }
    }
}
