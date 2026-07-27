using System;
using System.Drawing;
using System.Windows.Forms;

namespace Evanesco
{
    // Numeric crop entry with presets for the usual burned-in offenders: a
    // subtitle band along the bottom, a timestamp strip across the top, a logo
    // in a corner. A visual picker would be friendlier but needs frame
    // extraction and a draggable overlay; this covers the common cases first.
    internal sealed class CropForm : Form
    {
        private readonly NumericUpDown xBox = new NumericUpDown();
        private readonly NumericUpDown yBox = new NumericUpDown();
        private readonly NumericUpDown widthBox = new NumericUpDown();
        private readonly NumericUpDown heightBox = new NumericUpDown();
        private readonly Label sourceLabel = new Label();
        private readonly Label noteLabel = new Label();
        private readonly int frameWidth;
        private readonly int frameHeight;

        public CropForm(CropRegion current, int frameWidth, int frameHeight, bool isFolder)
        {
            this.frameWidth = frameWidth > 0 ? frameWidth : 4096;
            this.frameHeight = frameHeight > 0 ? frameHeight : 4096;

            Text = "Crop region";
            ClientSize = new Size(360, 290);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            Font = new Font("Segoe UI", 9F);
            BackColor = Color.White;

            sourceLabel.SetBounds(16, 12, 328, 18);
            sourceLabel.Text = frameWidth > 0 && frameHeight > 0
                ? "Source frame: " + frameWidth + " x " + frameHeight
                : "Source frame size unknown.";

            noteLabel.SetBounds(16, 32, 328, 34);
            noteLabel.ForeColor = Color.FromArgb(110, 110, 120);
            noteLabel.Text = isFolder
                ? "A folder is selected. The same region is applied to every clip and clamped to each frame."
                : "Values are in pixels and are clamped to the frame.";

            AddField("X", xBox, 78, this.frameWidth);
            AddField("Y", yBox, 108, this.frameHeight);
            AddField("Width", widthBox, 138, this.frameWidth);
            AddField("Height", heightBox, 168, this.frameHeight);

            if (current != null)
            {
                xBox.Value = Clamp(current.X, this.frameWidth);
                yBox.Value = Clamp(current.Y, this.frameHeight);
                widthBox.Value = Clamp(current.Width, this.frameWidth);
                heightBox.Value = Clamp(current.Height, this.frameHeight);
            }
            else
            {
                widthBox.Value = this.frameWidth;
                heightBox.Value = this.frameHeight;
            }

            AddPreset("Trim bottom 10%", 16, 202, delegate { ApplyTrim(0, 0, 0, 10); });
            AddPreset("Trim top 10%", 128, 202, delegate { ApplyTrim(0, 10, 0, 0); });
            AddPreset("Full frame", 240, 202, delegate { ApplyTrim(0, 0, 0, 0); });

            Button ok = new Button();
            ok.Text = "OK";
            ok.SetBounds(176, 246, 80, 28);
            ok.DialogResult = DialogResult.OK;

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.SetBounds(264, 246, 80, 28);
            cancel.DialogResult = DialogResult.Cancel;

            Button clear = new Button();
            clear.Text = "No crop";
            clear.SetBounds(16, 246, 80, 28);
            clear.Click += delegate
            {
                Cleared = true;
                DialogResult = DialogResult.OK;
            };

            Controls.Add(sourceLabel);
            Controls.Add(noteLabel);
            Controls.Add(clear);
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        public bool Cleared { get; private set; }

        private static decimal Clamp(int value, int max)
        {
            if (value < 0)
                return 0;

            return value > max ? max : value;
        }

        private void AddField(string caption, NumericUpDown box, int top, int max)
        {
            Label label = new Label();
            label.Text = caption;
            label.SetBounds(16, top + 3, 60, 18);

            box.Minimum = 0;
            box.Maximum = max;
            box.Increment = 2;
            box.SetBounds(84, top, 100, 22);

            Controls.Add(label);
            Controls.Add(box);
        }

        private void AddPreset(string caption, int left, int top, EventHandler onClick)
        {
            Button button = new Button();
            button.Text = caption;
            button.SetBounds(left, top, 104, 28);
            button.Click += onClick;
            Controls.Add(button);
        }

        private void ApplyTrim(int leftPercent, int topPercent, int rightPercent, int bottomPercent)
        {
            int left = frameWidth * leftPercent / 100;
            int top = frameHeight * topPercent / 100;
            int right = frameWidth * rightPercent / 100;
            int bottom = frameHeight * bottomPercent / 100;

            xBox.Value = Clamp(left, frameWidth);
            yBox.Value = Clamp(top, frameHeight);
            widthBox.Value = Clamp(frameWidth - left - right, frameWidth);
            heightBox.Value = Clamp(frameHeight - top - bottom, frameHeight);
        }

        public CropRegion ResolveCrop()
        {
            if (Cleared)
                return null;

            int width = (int)widthBox.Value;
            int height = (int)heightBox.Value;
            if (width < 2 || height < 2)
                return null;

            if (width >= frameWidth && height >= frameHeight
                && xBox.Value == 0 && yBox.Value == 0)
            {
                return null;
            }

            return new CropRegion
            {
                X = (int)xBox.Value,
                Y = (int)yBox.Value,
                Width = width,
                Height = height
            };
        }
    }
}
