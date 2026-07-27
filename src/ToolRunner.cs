using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Evanesco
{
    internal sealed class ToolResult
    {
        public string Output { get; private set; }
        public int ExitCode { get; private set; }

        public ToolResult(string output, int exitCode)
        {
            Output = output;
            ExitCode = exitCode;
        }
    }

    internal static class ToolRunner
    {
        public static Task<ToolResult> RunAsync(string executablePath, string arguments)
        {
            return Task.Factory.StartNew(
                delegate { return Run(executablePath, arguments); },
                CancellationToken.None,
                TaskCreationOptions.DenyChildAttach,
                TaskScheduler.Default);
        }

        // Long re-encodes need live feedback and a way out. ffmpeg's
        // "-progress pipe:1" writes machine-readable counters to stdout while
        // real diagnostics stay on stderr, so stdout is routed to the callback
        // and only stderr is buffered into the visible result.
        public static Task<ToolResult> RunWithProgressAsync(
            string executablePath,
            string arguments,
            Action<string> onProgressLine,
            CancellationToken cancellationToken)
        {
            return Task.Factory.StartNew(
                delegate
                {
                    return RunWithProgress(
                        executablePath, arguments, onProgressLine, cancellationToken);
                },
                CancellationToken.None,
                TaskCreationOptions.DenyChildAttach,
                TaskScheduler.Default);
        }

        private static ToolResult RunWithProgress(
            string executablePath,
            string arguments,
            Action<string> onProgressLine,
            CancellationToken cancellationToken)
        {
            StringBuilder errors = new StringBuilder();
            object errorLock = new object();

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
                    if (e.Data == null)
                    {
                        stdoutDone.Set();
                        return;
                    }

                    if (onProgressLine != null)
                        onProgressLine(e.Data);
                };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    AppendLine(errors, errorLock, stderrDone, e.Data);
                };

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                using (cancellationToken.Register(delegate { KillQuietly(process); }))
                {
                    process.WaitForExit();
                }

                stdoutDone.WaitOne();
                stderrDone.WaitOne();

                if (cancellationToken.IsCancellationRequested)
                    return new ToolResult("Cancelled.", -1);

                return new ToolResult(errors.ToString().TrimEnd(), process.ExitCode);
            }
        }

        private static void KillQuietly(Process process)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill();
            }
            catch (InvalidOperationException)
            {
                // Process already exited between the check and the kill.
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Access denied while the process was tearing down anyway.
            }
        }

        private static ToolResult Run(string executablePath, string arguments)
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

                return new ToolResult(output.ToString().TrimEnd(), process.ExitCode);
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
