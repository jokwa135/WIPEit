using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Evanesco
{
    internal sealed class MainForm : Form
    {
        private readonly string exifToolPath;
        private readonly string ffmpegPath;
        private readonly string ffprobePath;
        private readonly string qpdfPath;
        private readonly Label dropLabel = new Label();
        private readonly TextBox pathBox = new TextBox();
        private readonly Label presetLabel = new Label();
        private readonly ComboBox presetBox = new ComboBox();
        private readonly Button settingsButton = new Button();
        private readonly Label presetDetail = new Label();
        private readonly CheckBox copyBox = new CheckBox();
        private readonly Button removeButton = new Button();
        private readonly Button rewriteButton = new Button();
        private readonly ProgressBar progressBar = new ProgressBar();
        private readonly Button cancelButton = new Button();
        private readonly TextBox outputBox = new TextBox();
        private readonly ToolTip hints = new ToolTip();

        private string selectedPath;
        private bool running;
        private CancellationTokenSource cancellation;

        // The live configuration. Choosing a preset replaces it; opening
        // Settings edits it and switches the selector to Custom.
        private CleanOptions options = CleanPresets.Build(CleanPreset.Quick);

        public MainForm(
            string exifToolPath, string ffmpegPath, string ffprobePath, string qpdfPath)
        {
            this.exifToolPath = exifToolPath;
            this.ffmpegPath = ffmpegPath;
            this.ffprobePath = ffprobePath;
            this.qpdfPath = qpdfPath;

            Text = "Evanesco";
            // /win32icon only sets the icon Explorer and the taskbar use. A Form
            // paints its title bar from its own Icon property, which otherwise
            // stays on the stock WinForms default.
            using (Stream iconStream = typeof(MainForm).Assembly
                .GetManifestResourceStream("Evanesco.Icon.ico"))
            {
                if (iconStream != null)
                    Icon = new Icon(iconStream);
            }

            ClientSize = new Size(520, 600);
            MinimumSize = new Size(440, 540);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            AllowDrop = true;
            Font = new Font("Segoe UI", 9F);
            BackColor = Color.White;

            dropLabel.Text = "Drop one file or folder here";
            dropLabel.TextAlign = ContentAlignment.MiddleCenter;
            dropLabel.BorderStyle = BorderStyle.FixedSingle;
            dropLabel.BackColor = Color.FromArgb(247, 247, 250);
            dropLabel.ForeColor = Color.FromArgb(42, 36, 86);
            dropLabel.Font = new Font("Segoe UI", 11F);

            pathBox.ReadOnly = true;
            pathBox.BackColor = Color.White;

            presetLabel.Text = "Preset";
            presetLabel.ForeColor = Color.FromArgb(42, 36, 86);
            presetLabel.TextAlign = ContentAlignment.MiddleLeft;

            presetBox.DropDownStyle = ComboBoxStyle.DropDownList;
            presetBox.Items.Add(CleanPresets.Describe(CleanPreset.Quick));
            presetBox.Items.Add(CleanPresets.Describe(CleanPreset.Thorough));
            presetBox.Items.Add(CleanPresets.Describe(CleanPreset.Maximum));
            presetBox.Items.Add(CleanPresets.Describe(CleanPreset.Custom));
            presetBox.SelectedIndex = 0;
            presetBox.SelectedIndexChanged += OnPresetChanged;

            settingsButton.Text = "Settings...";
            settingsButton.Click += OnSettingsClicked;

            presetDetail.ForeColor = Color.FromArgb(110, 110, 120);
            presetDetail.TextAlign = ContentAlignment.MiddleLeft;

            copyBox.Text = "Clean to a copy (leave the original untouched)";
            copyBox.ForeColor = Color.FromArgb(42, 36, 86);
            copyBox.FlatStyle = FlatStyle.System;
            copyBox.UseVisualStyleBackColor = true;
            copyBox.CheckedChanged += delegate
            {
                options.Output = copyBox.Checked ? OutputMode.Copy : OutputMode.InPlace;
            };

            removeButton.Text = "Remove Metadata";
            removeButton.Enabled = false;
            removeButton.Height = 36;
            removeButton.Click += async delegate { await RunAsync(null); };

            rewriteButton.Text = "Rewrite Metadata...";
            rewriteButton.Enabled = false;
            rewriteButton.Height = 30;
            rewriteButton.Click += OnRewriteClicked;

            progressBar.Minimum = 0;
            progressBar.Maximum = 100;

            cancelButton.Text = "Cancel";
            cancelButton.Enabled = false;
            cancelButton.Click += delegate
            {
                if (cancellation != null)
                    cancellation.Cancel();

                cancelButton.Enabled = false;
            };

            outputBox.Multiline = true;
            outputBox.ReadOnly = true;
            outputBox.ScrollBars = ScrollBars.Both;
            outputBox.WordWrap = false;
            outputBox.Font = new Font("Consolas", 9F);
            outputBox.BackColor = Color.FromArgb(18, 18, 20);
            outputBox.ForeColor = Color.Gainsboro;

            Controls.Add(dropLabel);
            Controls.Add(pathBox);
            Controls.Add(presetLabel);
            Controls.Add(presetBox);
            Controls.Add(settingsButton);
            Controls.Add(presetDetail);
            Controls.Add(copyBox);
            Controls.Add(removeButton);
            Controls.Add(rewriteButton);
            Controls.Add(progressBar);
            Controls.Add(cancelButton);
            Controls.Add(outputBox);

            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            dropLabel.AllowDrop = true;
            dropLabel.DragEnter += OnDragEnter;
            dropLabel.DragDrop += OnDragDrop;
            Resize += delegate { LayoutControls(); };
            LayoutControls();
            SyncFromOptions();
            UpdateButtons();
        }

        private void LayoutControls()
        {
            int margin = 16;
            int width = ClientSize.Width - margin * 2;
            dropLabel.SetBounds(margin, margin, width, 100);
            pathBox.SetBounds(margin, 128, width, 25);
            presetLabel.SetBounds(margin, 161, 52, 24);
            presetBox.SetBounds(margin + 56, 160, width - 56 - 96, 24);
            settingsButton.SetBounds(margin + width - 92, 159, 92, 26);
            presetDetail.SetBounds(margin, 190, width, 18);
            copyBox.SetBounds(margin, 214, width, 20);
            removeButton.SetBounds(margin, 242, width, 36);
            rewriteButton.SetBounds(margin, 284, width, 30);
            progressBar.SetBounds(margin, 324, width - 92, 22);
            cancelButton.SetBounds(margin + width - 84, 323, 84, 26);
            outputBox.SetBounds(margin, 360, width, ClientSize.Height - 376);
        }

        private CleanPreset SelectedPreset()
        {
            return (CleanPreset)presetBox.SelectedIndex;
        }

        private void OnPresetChanged(object sender, EventArgs e)
        {
            if (SelectedPreset() == CleanPreset.Custom)
            {
                SyncFromOptions();
                return;
            }

            options = CleanPresets.Build(SelectedPreset());
            SyncFromOptions();
        }

        private void OnSettingsClicked(object sender, EventArgs e)
        {
            if (running)
                return;

            using (SettingsForm dialog = new SettingsForm(options))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;

                options = dialog.ResolveOptions();
            }

            // Hand-edited settings are no longer any named preset.
            presetBox.SelectedIndexChanged -= OnPresetChanged;
            presetBox.SelectedIndex = (int)CleanPreset.Custom;
            presetBox.SelectedIndexChanged += OnPresetChanged;

            SyncFromOptions();
        }

        // Keeps the visible controls honest about what is actually configured,
        // including when the safety interlock has overridden a choice.
        private void SyncFromOptions()
        {
            copyBox.Checked = options.Output == OutputMode.Copy;

            bool forced = options.Documents != null && options.Documents.AnyDestructive;
            copyBox.Enabled = !running && !forced;

            string detail = "Video: " + options.Encode.Tier.ToString().ToLowerInvariant();
            if (options.NormalizeEncoderFingerprints)
                detail += " | JPEG re-encoded";
            if (options.FileSystem.ClearAllAlternateStreams)
                detail += " | all data streams";
            if (options.FileSystem.NeutralizeFileName)
                detail += " | renamed";
            if (forced)
                detail += " | copy forced (destructive option on)";

            presetDetail.Text = detail;
            hints.SetToolTip(settingsButton,
                "Per-layer options for video, images, documents, and the filesystem.");
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (running)
            {
                e.Effect = DragDropEffects.None;
                return;
            }

            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            e.Effect = paths != null && paths.Length == 1
                ? DragDropEffects.Copy
                : DragDropEffects.None;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            if (running)
                return;

            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null || paths.Length != 1)
                return;

            selectedPath = paths[0];
            pathBox.Text = selectedPath;
            outputBox.Clear();
            progressBar.Value = 0;
            UpdateButtons();
        }

        private async void OnRewriteClicked(object sender, EventArgs e)
        {
            if (running || !HasSelection())
                return;

            RewriteProfile profile;
            using (RewriteForm dialog = new RewriteForm())
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;

                profile = dialog.ResolveProfile();
            }

            await RunAsync(profile);
        }

        private bool HasSelection()
        {
            return selectedPath != null
                && (File.Exists(selectedPath) || Directory.Exists(selectedPath));
        }

        private void UpdateButtons()
        {
            bool enabled = !running && HasSelection();
            removeButton.Enabled = enabled;
            rewriteButton.Enabled = enabled;
            presetBox.Enabled = !running;
            settingsButton.Enabled = !running;
            SyncFromOptions();
        }

        private async Task RunAsync(RewriteProfile profile)
        {
            if (running || !HasSelection())
                return;

            string runPath = selectedPath;
            options.Profile = profile;
            options.ApplySafetyInterlock();

            running = true;
            UpdateButtons();
            AllowDrop = false;
            dropLabel.AllowDrop = false;
            cancelButton.Enabled = true;
            progressBar.Value = 0;
            outputBox.Text = (profile == null ? "Removing metadata..." : "Rewriting metadata...")
                + (options.Encode.Tier == EncodeTier.Standard
                    ? ""
                    : "  Re-encoding, this takes a while.")
                + (options.Output == OutputMode.Copy
                    ? "  Writing to a copy; the original will not be modified."
                    : "")
                + Environment.NewLine;

            cancellation = new CancellationTokenSource();
            Progress<ProcessProgress> progress = new Progress<ProcessProgress>(OnProgress);

            try
            {
                ToolResult result = await Remover.ProcessAsync(
                    exifToolPath, ffmpegPath, ffprobePath, qpdfPath, runPath,
                    options, progress, cancellation.Token);
                outputBox.Text = (result.Output + Environment.NewLine
                    + "Exit code: " + result.ExitCode).Trim();
            }
            catch (Exception error)
            {
                outputBox.Text = "Error: " + error.Message;
            }
            finally
            {
                cancellation.Dispose();
                cancellation = null;
                running = false;
                AllowDrop = true;
                dropLabel.AllowDrop = true;
                cancelButton.Enabled = false;
                progressBar.Value = 0;
                // The title carries live progress while running; leaving it set
                // stranded the window on the last reported percentage, which is
                // almost never 100.
                Text = "Evanesco";
                UpdateButtons();
            }
        }

        private void OnProgress(ProcessProgress value)
        {
            if (value == null)
                return;

            progressBar.Value = Math.Max(0, Math.Min(100, value.Percent));
            string prefix = value.FileCount > 1
                ? "[" + (value.FileIndex + 1) + "/" + value.FileCount + "] "
                : "";
            Text = "Evanesco - " + prefix + value.FileName + " " + value.Percent + "%";
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (running)
            {
                e.Cancel = true;
                outputBox.Text += Environment.NewLine
                    + "Wait for current operation to finish, or press Cancel.";
                return;
            }

            base.OnFormClosing(e);
        }
    }
}
