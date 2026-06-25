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

                using (System.IO.Stream zip = typeof(Program).Assembly
                    .GetManifestResourceStream("Evanesco.ExifTool.zip"))
                using (ExifToolRuntime runtime = new ExifToolRuntime(zip))
                    Application.Run(new MainForm(runtime.ExecutablePath));
            }
        }
    }
}
