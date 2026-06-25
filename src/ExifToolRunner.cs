using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Evanesco
{
    internal sealed class ExifToolResult
    {
        public string Output { get; private set; }
        public int ExitCode { get; private set; }

        public ExifToolResult(string output, int exitCode)
        {
            Output = output;
            ExitCode = exitCode;
        }
    }

    internal static class ExifToolRunner
    {
        public static Task<ExifToolResult> RunAsync(string executablePath, string arguments)
        {
            return Task.Factory.StartNew(
                delegate { return Run(executablePath, arguments); },
                CancellationToken.None,
                TaskCreationOptions.DenyChildAttach,
                TaskScheduler.Default);
        }

        private static ExifToolResult Run(string executablePath, string arguments)
        {
            StringBuilder output = new StringBuilder();
            object outputLock = new object();

            using (ManualResetEvent stdoutDone = new ManualResetEvent(false))
            using (ManualResetEvent stderrDone = new ManualResetEvent(false))
            using (Process process = new Process())
            {
                process.StartInfo = new ProcessStartInfo
                {
                    FileName = executablePath,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    AppendLine(output, outputLock, stdoutDone, e.Data);
                };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    AppendLine(output, outputLock, stderrDone, e.Data);
                };

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                process.WaitForExit();
                stdoutDone.WaitOne();
                stderrDone.WaitOne();

                return new ExifToolResult(output.ToString().TrimEnd(), process.ExitCode);
            }
        }

        private static void AppendLine(
            StringBuilder output,
            object outputLock,
            ManualResetEvent completed,
            string line)
        {
            if (line == null)
            {
                completed.Set();
                return;
            }

            lock (outputLock)
                output.AppendLine(line);
        }
    }
}
