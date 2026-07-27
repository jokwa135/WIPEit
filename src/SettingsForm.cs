using System;
using System.Drawing;
using System.Windows.Forms;

namespace Evanesco
{
    // Everything the main window deliberately does not show. Grouped by the
    // layer it acts on, and ordered within each tab from safe to destructive so
    // the risky choices are visibly at the bottom rather than mixed in.
    internal sealed class SettingsForm : Form
    {
        private readonly CleanOptions options;

        private readonly ComboBox tierBox = new ComboBox();
        private readonly CheckBox restoreBox = new CheckBox();
        private readonly Button cropButton = new Button();
        private readonly Label cropLabel = new Label();

        private readonly CheckBox jpegBox = new CheckBox();

        private readonly CheckBox rewritePdfBox = new CheckBox();
        private readonly CheckBox croppedImageBox = new CheckBox();
        private readonly CheckBox trackedChangesBox = new CheckBox();
        private readonly CheckBox commentsBox = new CheckBox();
        private readonly CheckBox notesBox = new CheckBox();
        private readonly CheckBox hiddenSheetsBox = new CheckBox();
        private readonly CheckBox embeddedObjectsBox = new CheckBox();

        private readonly CheckBox streamsBox = new CheckBox();
        private readonly CheckBox timestampsBox = new CheckBox();
        private readonly CheckBox renameBox = new CheckBox();

        private readonly CheckBox verifyBox = new CheckBox();
        private readonly Label interlockLabel = new Label();

        private CropRegion crop;

        public SettingsForm(CleanOptions current)
        {
            options = current ?? new CleanOptions();
            crop = options.Encode != null ? options.Encode.Crop : null;

            Text = "Evanesco settings";
            ClientSize = new Size(520, 470);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            Font = new Font("Segoe UI", 9F);
            BackColor = Color.White;

            TabControl tabs = new TabControl();
            tabs.SetBounds(12, 12, 496, 380);
            tabs.TabPages.Add(BuildVideoTab());
            tabs.TabPages.Add(BuildImageTab());
            tabs.TabPages.Add(BuildDocumentTab());
            tabs.TabPages.Add(BuildFileSystemTab());

            verifyBox.Text = "Verify after cleaning and report what remains";
            verifyBox.Checked = options.Verify;
            verifyBox.FlatStyle = FlatStyle.System;
            verifyBox.SetBounds(14, 398, 340, 20);

            // Kept clear of the buttons on both axes; overlapping them clipped
            // the OK button's face.
            interlockLabel.SetBounds(14, 420, 316, 34);
            interlockLabel.ForeColor = Color.FromArgb(150, 60, 60);

            Button ok = new Button();
            ok.Text = "OK";
            ok.SetBounds(340, 426, 80, 28);
            ok.DialogResult = DialogResult.OK;

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.SetBounds(428, 426, 80, 28);
            cancel.DialogResult = DialogResult.Cancel;

            Controls.Add(tabs);
            Controls.Add(verifyBox);
            Controls.Add(interlockLabel);
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            UpdateInterlockNotice();
        }

        // Explanatory text wraps, so the height has to be given rather than
        // assumed -- a fixed 32px clipped every caption mid-sentence.
        private static Label Caption(string text, int top, int width, int height)
        {
            Label label = new Label();
            label.Text = text;
            label.ForeColor = Color.FromArgb(110, 110, 120);
            label.SetBounds(14, top, width, height);
            return label;
        }

        private void Wire(CheckBox box, string text, bool value, int top, EventHandler changed)
        {
            box.Text = text;
            box.Checked = value;
            box.FlatStyle = FlatStyle.System;
            box.UseVisualStyleBackColor = true;
            box.SetBounds(14, top, 450, 20);
            if (changed != null)
                box.CheckedChanged += changed;
        }

        private TabPage BuildVideoTab()
        {
            TabPage page = new TabPage("Video");
            page.BackColor = Color.White;

            Label level = new Label();
            level.Text = "Cleaning level";
            level.SetBounds(14, 16, 100, 20);

            tierBox.DropDownStyle = ComboBoxStyle.DropDownList;
            tierBox.Items.Add("Standard - lossless remux, no quality loss");
            tierBox.Items.Add("Deep - re-encode, 1% zoom");
            tierBox.Items.Add("Maximum - re-encode, denoise, half resolution");
            tierBox.SelectedIndex = options.Encode == null
                ? 0
                : (int)options.Encode.Tier;
            tierBox.SetBounds(14, 38, 450, 24);
            tierBox.SelectedIndexChanged += delegate { UpdateVideoEnabled(); };

            Wire(restoreBox, "Restore original resolution (upscale after processing)",
                options.Encode != null && options.Encode.RestoreResolution, 72, null);

            cropButton.Text = "Set crop region...";
            cropButton.SetBounds(14, 100, 132, 26);
            cropButton.Click += OnCropClicked;

            cropLabel.SetBounds(156, 102, 300, 22);
            cropLabel.ForeColor = Color.FromArgb(110, 110, 120);

            page.Controls.Add(level);
            page.Controls.Add(tierBox);
            page.Controls.Add(restoreBox);
            page.Controls.Add(cropButton);
            page.Controls.Add(cropLabel);
            page.Controls.Add(Caption(
                "Deep and Maximum re-encode the video, which costs one compression "
                + "generation. Standard copies the streams untouched.", 140, 450, 50));

            UpdateVideoEnabled();
            return page;
        }

        private TabPage BuildImageTab()
        {
            TabPage page = new TabPage("Images");
            page.BackColor = Color.White;

            Wire(jpegBox, "Normalize JPEG quantization tables (re-encodes the image)",
                options.NormalizeEncoderFingerprints, 16, null);

            page.Controls.Add(jpegBox);
            page.Controls.Add(Caption(
                "Cameras and editors use characteristic JPEG compression tables that "
                + "survive metadata stripping. Replacing them costs a compression "
                + "generation.", 44, 450, 60));
            return page;
        }

        private TabPage BuildDocumentTab()
        {
            TabPage page = new TabPage("Documents");
            page.BackColor = Color.White;

            Label active = new Label();
            active.Text = "Document properties are always cleared. Content changes are optional:";
            active.ForeColor = Color.FromArgb(42, 36, 86);
            active.SetBounds(14, 12, 460, 18);

            Wire(rewritePdfBox, "Rebuild PDFs so hidden metadata is physically removed",
                options.Documents.RewritePdf, 36, null);
            Wire(commentsBox, "Remove comments",
                options.Documents.RemoveComments, 60, null);
            Wire(notesBox, "Remove speaker notes",
                options.Documents.RemoveSpeakerNotes, 84, null);
            Wire(trackedChangesBox, "Accept tracked changes (discards edit history)",
                options.Documents.AcceptTrackedChanges, 108, null);

            Label warning = new Label();
            warning.Text = "May break the file:";
            warning.ForeColor = Color.FromArgb(150, 60, 60);
            warning.SetBounds(14, 140, 200, 18);

            Wire(hiddenSheetsBox, "Remove hidden worksheets",
                options.Documents.RemoveHiddenSheets, 162,
                delegate { UpdateInterlockNotice(); });

            page.Controls.Add(active);
            page.Controls.Add(rewritePdfBox);
            page.Controls.Add(commentsBox);
            page.Controls.Add(notesBox);
            page.Controls.Add(trackedChangesBox);
            page.Controls.Add(warning);
            page.Controls.Add(hiddenSheetsBox);
            page.Controls.Add(Caption(
                "A hidden worksheet often holds the formulas the visible sheets "
                + "reference, so removing it can break the workbook. Enabling this "
                + "forces cleaning to a copy. When it is off, hidden sheets are still "
                + "reported so you know they are there.\r\n\r\n"
                + "Rebuilding a PDF drops outlines, attachments, and form definitions.",
                190, 460, 120));
            return page;
        }

        private TabPage BuildFileSystemTab()
        {
            TabPage page = new TabPage("Filesystem");
            page.BackColor = Color.White;

            Wire(timestampsBox, "Reset created, modified, and accessed timestamps",
                options.FileSystem.ResetTimestamps, 16, null);
            Wire(streamsBox, "Remove all alternate data streams, not just Zone.Identifier",
                options.FileSystem.ClearAllAlternateStreams, 40, null);
            Wire(renameBox, "Replace the filename with a neutral one",
                options.FileSystem.NeutralizeFileName, 64, null);

            page.Controls.Add(timestampsBox);
            page.Controls.Add(streamsBox);
            page.Controls.Add(renameBox);
            page.Controls.Add(Caption(
                "Alternate data streams travel with a file when it is copied between "
                + "NTFS volumes. Filenames leak as reliably as metadata does.", 96, 450, 50));
            return page;
        }

        private void UpdateVideoEnabled()
        {
            bool reencoding = tierBox.SelectedIndex > 0;
            restoreBox.Enabled = tierBox.SelectedIndex == 2;
            cropButton.Enabled = reencoding;
            cropLabel.Text = !reencoding
                ? "Cropping needs Deep or Maximum"
                : crop == null
                    ? "Full frame - nothing cropped"
                    : crop.Width + " x " + crop.Height + " at " + crop.X + ", " + crop.Y;
        }

        private void UpdateInterlockNotice()
        {
            interlockLabel.Text = hiddenSheetsBox.Checked || embeddedObjectsBox.Checked
                ? "A destructive option is on, so cleaning will write to a copy."
                : "";
        }

        private void OnCropClicked(object sender, EventArgs e)
        {
            using (CropForm dialog = new CropForm(crop, 0, 0, false))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;

                crop = dialog.ResolveCrop();
            }

            UpdateVideoEnabled();
        }

        public CleanOptions ResolveOptions()
        {
            CleanOptions resolved = new CleanOptions
            {
                Output = options.Output,
                Profile = options.Profile,
                Verify = verifyBox.Checked,
                NormalizeEncoderFingerprints = jpegBox.Checked,
                Encode = new EncodeOptions
                {
                    Tier = (EncodeTier)tierBox.SelectedIndex,
                    ZoomPercent = tierBox.SelectedIndex == 0 ? 0 : 1.0,
                    Crop = tierBox.SelectedIndex == 0 ? null : crop,
                    RestoreResolution = tierBox.SelectedIndex == 2 && restoreBox.Checked
                },
                // RemoveCroppedImageData and the remaining destructive flags are
                // still unimplemented, so they stay off and off the dialog
                // rather than appearing to work.
                Documents = new DocumentOptions
                {
                    RewritePdf = rewritePdfBox.Checked,
                    RemoveComments = commentsBox.Checked,
                    RemoveSpeakerNotes = notesBox.Checked,
                    AcceptTrackedChanges = trackedChangesBox.Checked,
                    RemoveHiddenSheets = hiddenSheetsBox.Checked,
                    RemoveCroppedImageData = false
                },
                FileSystem = new FileSystemOptions
                {
                    ClearZoneIdentifier = true,
                    ResetTimestamps = timestampsBox.Checked,
                    ClearAllAlternateStreams = streamsBox.Checked,
                    NeutralizeFileName = renameBox.Checked
                }
            };

            resolved.ApplySafetyInterlock();
            return resolved;
        }
    }
}
