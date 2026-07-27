using System;
using System.Collections.Generic;

namespace Evanesco
{
    // Where cleaned output goes. Destructive options force Copy so that a
    // setting labelled "may break the file" can never cost the original.
    public enum OutputMode
    {
        InPlace,
        Copy
    }

    // How much work each finding represents, and whether Evanesco acted on it.
    public enum FindingAction
    {
        Removed,        // cleaned automatically
        RemovedOptIn,   // cleaned because the user enabled it
        Reported,       // found and deliberately left alone
        Failed          // attempted and could not be completed
    }

    // How dangerous an option is, so the UI can group and label consistently
    // rather than each screen inventing its own wording.
    public enum RiskTier
    {
        Safe,           // no visible change, nothing breaks
        RemovesContent, // content disappears, file still works
        MayBreakFile    // structural removal that can invalidate the document
    }

    // One thing Evanesco found in a file. The report is built from these, and
    // it is deliberately as interested in what was left alone as in what was
    // removed -- a privacy tool that only lists its successes is not honest.
    public sealed class Finding
    {
        public string Layer;        // "metadata", "bitstream", "document", "filesystem"
        public string Item;         // human-readable, e.g. "2 hidden worksheets"
        public FindingAction Action;
        public string Detail;       // why it was left, or what was done

        public Finding(string layer, string item, FindingAction action, string detail)
        {
            Layer = layer;
            Item = item;
            Action = action;
            Detail = detail;
        }
    }

    // Document property clearing and ZIP timestamp normalisation always run.
    // The flags below are content changes and are therefore opt-in. Anything
    // still unimplemented defaults to false and is absent from the settings
    // dialog, so no option can be switched on and silently do nothing.
    public sealed class DocumentOptions
    {
        // NOT IMPLEMENTED. Would discard the hidden un-cropped area of an
        // embedded image; the visible result is identical.
        public bool RemoveCroppedImageData;

        // Rebuilds PDFs from their pages so superseded metadata objects are
        // physically discarded rather than merely hidden. Implemented. Grouped
        // with the content-removing options because document-level structures
        // outside the page tree -- outlines, attachments, the form catalog --
        // are not carried across.
        public bool RewritePdf;

        // Remove content but leave a working file.
        public bool AcceptTrackedChanges;
        public bool RemoveComments;
        public bool RemoveSpeakerNotes;

        // May break the file: a hidden sheet often holds the formulas the
        // visible sheets reference. When this is off the sheets are still
        // reported, so the user learns they exist without risking the workbook.
        public bool RemoveHiddenSheets;

        // NOT IMPLEMENTED.
        public bool RemoveEmbeddedObjects;
        public bool FlattenPdfForms;

        public bool AnyDestructive
        {
            get
            {
                return RemoveHiddenSheets || RemoveEmbeddedObjects || FlattenPdfForms;
            }
        }
    }

    public sealed class FileSystemOptions
    {
        public bool ClearZoneIdentifier = true;
        public bool ResetTimestamps = true;
        public bool ClearAllAlternateStreams;
        public bool NeutralizeFileName;
    }

    // Everything a cleaner needs to know, assembled once and passed down so
    // that adding an option does not mean threading a new parameter through
    // every call site.
    public sealed class CleanOptions
    {
        public OutputMode Output = OutputMode.InPlace;
        public EncodeOptions Encode = new EncodeOptions();
        public RewriteProfile Profile;      // null = remove rather than rewrite
        public DocumentOptions Documents = new DocumentOptions();
        public FileSystemOptions FileSystem = new FileSystemOptions();

        // Normalizes JPEG quantization tables and drops MP3 LAME/Xing encoder
        // headers -- the still-image and audio equivalents of the H.264 SEI.
        public bool NormalizeEncoderFingerprints;

        public bool Verify = true;

        // The interlock: anything that can invalidate a file writes to a copy
        // unless the caller has deliberately overridden it.
        public void ApplySafetyInterlock()
        {
            if (Documents != null && Documents.AnyDestructive)
                Output = OutputMode.Copy;
        }
    }

    // Named starting points, so most people never open the settings dialog.
    // Custom is not a preset so much as "whatever is currently configured".
    public enum CleanPreset
    {
        Quick,
        Thorough,
        Maximum,
        Custom
    }

    public static class CleanPresets
    {
        public static string Describe(CleanPreset preset)
        {
            switch (preset)
            {
                case CleanPreset.Quick:
                    return "Quick - metadata only, no quality loss";
                case CleanPreset.Thorough:
                    return "Thorough - re-encode video and images, clean to a copy";
                case CleanPreset.Maximum:
                    return "Maximum - strongest available, visible quality loss";
                default:
                    return "Custom - configured in Settings";
            }
        }

        public static CleanOptions Build(CleanPreset preset)
        {
            CleanOptions options = new CleanOptions();

            switch (preset)
            {
                case CleanPreset.Quick:
                    // The historical default: lossless, in place, fast.
                    options.Encode.Tier = EncodeTier.Standard;
                    options.Encode.ZoomPercent = 0;
                    break;

                case CleanPreset.Thorough:
                    options.Encode.Tier = EncodeTier.Deep;
                    options.Encode.ZoomPercent = 1.0;
                    options.NormalizeEncoderFingerprints = true;
                    options.FileSystem.ClearAllAlternateStreams = true;
                    options.Documents.RewritePdf = true;
                    options.Output = OutputMode.Copy;
                    break;

                case CleanPreset.Maximum:
                    options.Encode.Tier = EncodeTier.Maximum;
                    options.Encode.ZoomPercent = 1.0;
                    options.Encode.RestoreResolution = true;
                    options.NormalizeEncoderFingerprints = true;
                    options.FileSystem.ClearAllAlternateStreams = true;
                    options.Documents.RewritePdf = true;
                    options.Output = OutputMode.Copy;
                    break;
            }

            // Presets deliberately never enable anything that can invalidate a
            // file; those stay explicit choices in the settings dialog.
            options.ApplySafetyInterlock();
            return options;
        }
    }

    public sealed class CleanResult
    {
        public string Path;
        public string OutputPath;       // differs from Path in Copy mode
        public bool Succeeded;
        public string Message;
        public readonly List<Finding> Findings = new List<Finding>();

        public CleanResult(string path)
        {
            Path = path;
            OutputPath = path;
        }

        public void Add(string layer, string item, FindingAction action, string detail)
        {
            Findings.Add(new Finding(layer, item, action, detail));
        }

        public int CountOf(FindingAction action)
        {
            int count = 0;
            foreach (Finding finding in Findings)
            {
                if (finding.Action == action)
                    count++;
            }

            return count;
        }
    }
}
