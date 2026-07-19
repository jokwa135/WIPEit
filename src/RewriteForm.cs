using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace Evanesco
{
    internal sealed class RewriteForm : Form
    {
        private readonly RadioButton genericRadio = new RadioButton();
        private readonly RadioButton randomizeRadio = new RadioButton();
        private readonly RadioButton customRadio = new RadioButton();

        private readonly TextBox makeBox = new TextBox();
        private readonly TextBox modelBox = new TextBox();
        private readonly TextBox softwareBox = new TextBox();
        private readonly TextBox dateBox = new TextBox();
        private readonly TextBox latBox = new TextBox();
        private readonly TextBox lonBox = new TextBox();
        private readonly TextBox artistBox = new TextBox();
        private readonly TextBox copyrightBox = new TextBox();

        private readonly Label hintLabel = new Label();
        private readonly Button applyButton = new Button();
        private readonly Button cancelButton = new Button();

        public RewriteMode SelectedMode { get; private set; }

        public RewriteForm()
        {
            Text = "Rewrite Metadata";
            ClientSize = new Size(420, 470);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            Font = new Font("Segoe UI", 9F);
            BackColor = Color.White;

            genericRadio.Text = "Generic (fixed decoy identity)";
            randomizeRadio.Text = "Randomize (new plausible values each run)";
            customRadio.Text = "Custom (type your own values)";
            genericRadio.Checked = true;
            genericRadio.CheckedChanged += delegate { OnModeChanged(); };
            randomizeRadio.CheckedChanged += delegate { OnModeChanged(); };
            customRadio.CheckedChanged += delegate { OnModeChanged(); };

            hintLabel.ForeColor = Color.FromArgb(90, 90, 96);
            hintLabel.AutoSize = false;

            applyButton.Text = "Apply";
            applyButton.DialogResult = DialogResult.OK;
            applyButton.Click += OnApply;
            cancelButton.Text = "Cancel";
            cancelButton.DialogResult = DialogResult.Cancel;

            AcceptButton = applyButton;
            CancelButton = cancelButton;

            Controls.Add(genericRadio);
            Controls.Add(randomizeRadio);
            Controls.Add(customRadio);
            AddField("Make", makeBox, 0);
            AddField("Model", modelBox, 1);
            AddField("Software", softwareBox, 2);
            AddField("Date (YYYY:MM:DD HH:MM:SS)", dateBox, 3);
            AddField("GPS latitude", latBox, 4);
            AddField("GPS longitude", lonBox, 5);
            AddField("Artist", artistBox, 6);
            AddField("Copyright", copyrightBox, 7);
            Controls.Add(hintLabel);
            Controls.Add(applyButton);
            Controls.Add(cancelButton);

            LayoutControls();
            OnModeChanged();
        }

        private readonly System.Collections.Generic.List<Label> fieldLabels =
            new System.Collections.Generic.List<Label>();
        private readonly System.Collections.Generic.List<TextBox> fieldBoxes =
            new System.Collections.Generic.List<TextBox>();

        private void AddField(string caption, TextBox box, int index)
        {
            Label label = new Label();
            label.Text = caption;
            label.AutoSize = false;
            fieldLabels.Add(label);
            fieldBoxes.Add(box);
            Controls.Add(label);
            Controls.Add(box);
        }

        private void LayoutControls()
        {
            int margin = 16;
            int width = ClientSize.Width - margin * 2;

            genericRadio.SetBounds(margin, margin, width, 22);
            randomizeRadio.SetBounds(margin, margin + 24, width, 22);
            customRadio.SetBounds(margin, margin + 48, width, 22);

            int top = margin + 82;
            int labelWidth = 170;
            for (int i = 0; i < fieldBoxes.Count; i++)
            {
                fieldLabels[i].SetBounds(margin, top + 3, labelWidth, 20);
                fieldBoxes[i].SetBounds(margin + labelWidth, top, width - labelWidth, 23);
                top += 30;
            }

            hintLabel.SetBounds(margin, top + 4, width, 34);
            applyButton.SetBounds(ClientSize.Width - margin - 90, top + 44, 90, 30);
            cancelButton.SetBounds(ClientSize.Width - margin - 190, top + 44, 90, 30);
        }

        private void OnModeChanged()
        {
            if (customRadio.Checked)
            {
                SelectedMode = RewriteMode.Custom;
                SetFieldsFromProfile(null, true);
                hintLabel.Text = "Enter any values you want. Blank fields stay removed.";
            }
            else if (randomizeRadio.Checked)
            {
                SelectedMode = RewriteMode.Randomize;
                SetFieldsFromProfile(Rewrite.Randomize(new Random()), false);
                hintLabel.Text = "Preview shown below. Fresh random values are generated when you click Apply.";
            }
            else
            {
                SelectedMode = RewriteMode.Generic;
                SetFieldsFromProfile(Rewrite.Generic(), false);
                hintLabel.Text = "The same fixed decoy identity is written every time.";
            }
        }

        private void SetFieldsFromProfile(RewriteProfile profile, bool editable)
        {
            foreach (TextBox box in fieldBoxes)
            {
                box.ReadOnly = !editable;
                box.BackColor = editable ? Color.White : Color.FromArgb(244, 244, 247);
            }

            if (profile == null)
            {
                if (editable)
                {
                    makeBox.Clear();
                    modelBox.Clear();
                    softwareBox.Clear();
                    dateBox.Clear();
                    latBox.Clear();
                    lonBox.Clear();
                    artistBox.Clear();
                    copyrightBox.Clear();
                }

                return;
            }

            makeBox.Text = profile.Make ?? "";
            modelBox.Text = profile.Model ?? "";
            softwareBox.Text = profile.Software ?? "";
            dateBox.Text = profile.DateTimeExif ?? "";
            latBox.Text = profile.GpsLat.HasValue
                ? profile.GpsLat.Value.ToString(CultureInfo.InvariantCulture) : "";
            lonBox.Text = profile.GpsLon.HasValue
                ? profile.GpsLon.Value.ToString(CultureInfo.InvariantCulture) : "";
            artistBox.Text = profile.Artist ?? "";
            copyrightBox.Text = profile.Copyright ?? "";
        }

        private void OnApply(object sender, EventArgs e)
        {
            if (SelectedMode != RewriteMode.Custom)
                return;

            if ((latBox.Text.Trim().Length > 0) != (lonBox.Text.Trim().Length > 0))
            {
                MessageBox.Show(
                    this,
                    "GPS latitude and longitude must both be set, or both be blank.",
                    "Evanesco",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
                return;
            }

            string error;
            if (!TryParseCustomProfile(out error))
            {
                MessageBox.Show(this, error, "Evanesco", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
            }
        }

        private RewriteProfile pending;

        private bool TryParseCustomProfile(out string error)
        {
            error = null;
            RewriteProfile profile = new RewriteProfile
            {
                Make = NullIfBlank(makeBox.Text),
                Model = NullIfBlank(modelBox.Text),
                Software = NullIfBlank(softwareBox.Text),
                DateTimeExif = NullIfBlank(dateBox.Text),
                Artist = NullIfBlank(artistBox.Text),
                Copyright = NullIfBlank(copyrightBox.Text)
            };

            string latText = latBox.Text.Trim();
            string lonText = lonBox.Text.Trim();
            if (latText.Length > 0 && lonText.Length > 0)
            {
                double lat, lon;
                if (!double.TryParse(latText, NumberStyles.Float, CultureInfo.InvariantCulture, out lat)
                    || lat < -90 || lat > 90)
                {
                    error = "GPS latitude must be a number between -90 and 90.";
                    return false;
                }
                if (!double.TryParse(lonText, NumberStyles.Float, CultureInfo.InvariantCulture, out lon)
                    || lon < -180 || lon > 180)
                {
                    error = "GPS longitude must be a number between -180 and 180.";
                    return false;
                }

                profile.GpsLat = lat;
                profile.GpsLon = lon;
            }

            pending = profile;
            return true;
        }

        // Resolves the final profile. Randomize is resolved here so each Apply
        // draws fresh values rather than reusing the preview.
        public RewriteProfile ResolveProfile()
        {
            switch (SelectedMode)
            {
                case RewriteMode.Generic:
                    return Rewrite.Generic();
                case RewriteMode.Randomize:
                    return Rewrite.Randomize(new Random());
                default:
                    return pending;
            }
        }

        private static string NullIfBlank(string value)
        {
            value = value == null ? null : value.Trim();
            return string.IsNullOrEmpty(value) ? null : value;
        }
    }
}
