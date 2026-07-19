using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Evanesco
{
    internal sealed class MainForm : Form
    {
        private readonly string exifToolPath;
        private readonly string ffmpegPath;
        private readonly Label dropLabel = new Label();
        private readonly TextBox pathBox = new TextBox();
        private readonly Button removeButton = new Button();
        private readonly Button rewriteButton = new Button();
        private readonly TextBox outputBox = new TextBox();
        private string selectedPath;
        private bool running;

        public MainForm(string exifToolPath, string ffmpegPath)
        {
            this.exifToolPath = exifToolPath;
            this.ffmpegPath = ffmpegPath;
            Text = "Evanesco";
            ClientSize = new Size(520, 470);
            MinimumSize = new Size(420, 400);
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

            removeButton.Text = "Remove Metadata";
            removeButton.Enabled = false;
            removeButton.Height = 36;
            removeButton.Click += async delegate { await RunAsync(null); };

            rewriteButton.Text = "Rewrite Metadata...";
            rewriteButton.Enabled = false;
            rewriteButton.Height = 30;
            rewriteButton.Click += OnRewriteClicked;

            outputBox.Multiline = true;
            outputBox.ReadOnly = true;
            outputBox.ScrollBars = ScrollBars.Both;
            outputBox.WordWrap = false;
            outputBox.Font = new Font("Consolas", 9F);
            outputBox.BackColor = Color.FromArgb(18, 18, 20);
            outputBox.ForeColor = Color.Gainsboro;

            Controls.Add(dropLabel);
            Controls.Add(pathBox);
            Controls.Add(removeButton);
            Controls.Add(rewriteButton);
            Controls.Add(outputBox);

            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            dropLabel.AllowDrop = true;
            dropLabel.DragEnter += OnDragEnter;
            dropLabel.DragDrop += OnDragDrop;
            Resize += delegate { LayoutControls(); };
            LayoutControls();
        }

        private void LayoutControls()
        {
            int margin = 16;
            int width = ClientSize.Width - margin * 2;
            dropLabel.SetBounds(margin, margin, width, 100);
            pathBox.SetBounds(margin, 128, width, 25);
            removeButton.SetBounds(margin, 165, width, 36);
            rewriteButton.SetBounds(margin, 207, width, 30);
            outputBox.SetBounds(margin, 249, width, ClientSize.Height - 265);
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
        }

        private async Task RunAsync(RewriteProfile profile)
        {
            if (running || !HasSelection())
                return;

            string runPath = selectedPath;
            running = true;
            UpdateButtons();
            AllowDrop = false;
            dropLabel.AllowDrop = false;
            outputBox.Text = (profile == null ? "Removing metadata..." : "Rewriting metadata...")
                + Environment.NewLine;

            try
            {
                ToolResult result = profile == null
                    ? await Remover.RemoveAsync(exifToolPath, ffmpegPath, runPath)
                    : await Remover.RewriteAsync(exifToolPath, ffmpegPath, runPath, profile);
                outputBox.Text = (result.Output + Environment.NewLine + "Exit code: " + result.ExitCode).Trim();
            }
            catch (Exception error)
            {
                outputBox.Text = "Error: " + error.Message;
            }
            finally
            {
                running = false;
                AllowDrop = true;
                dropLabel.AllowDrop = true;
                UpdateButtons();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (running)
            {
                e.Cancel = true;
                outputBox.Text += Environment.NewLine + "Wait for current operation to finish before closing.";
                return;
            }

            base.OnFormClosing(e);
        }
    }
}
