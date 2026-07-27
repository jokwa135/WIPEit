using System;
using System.Threading;
using System.Windows.Forms;

namespace Evanesco
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool created;
            using (Mutex singleInstance = new Mutex(true, @"Local\Evanesco.SingleInstance", out created))
            {
                if (!created)
                    return;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                using (System.IO.Stream exifToolZip = typeof(Program).Assembly
                    .GetManifestResourceStream("Evanesco.ExifTool.zip"))
                using (System.IO.Stream ffmpegZip = typeof(Program).Assembly
                    .GetManifestResourceStream("Evanesco.FFmpeg.zip"))
                using (System.IO.Stream qpdfZip = typeof(Program).Assembly
                    .GetManifestResourceStream("Evanesco.Qpdf.zip"))
                using (ToolRuntime runtime = new ToolRuntime(exifToolZip, ffmpegZip, qpdfZip))
                    Application.Run(new MainForm(
                        runtime.ExifToolPath, runtime.FFmpegPath,
                        runtime.FFprobePath, runtime.QpdfPath));
            }
        }
    }
}
