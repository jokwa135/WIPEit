using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using Evanesco;

internal static class Tests
{
    private static int failures;

    private static void Equal(string name, string expected, string actual)
    {
        if (expected == actual)
        {
            Console.WriteLine("PASS " + name);
            return;
        }

        failures++;
        Console.WriteLine("FAIL " + name);
        Console.WriteLine("  expected: " + expected);
        Console.WriteLine("  actual:   " + actual);
    }

    private static void Throws<T>(string name, Action action) where T : Exception
    {
        try
        {
            action();
            failures++;
            Console.WriteLine("FAIL " + name + " (no exception)");
        }
        catch (T)
        {
            Console.WriteLine("PASS " + name);
        }
    }

    private static void True(string name, bool value)
    {
        Equal(name, "True", value.ToString());
    }

    private static MemoryStream RuntimeZip()
    {
        MemoryStream stream = new MemoryStream();
        using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            WriteEntry(zip, "exiftool(-k).exe", "tool");
            WriteEntry(zip, "exiftool_files/config.txt", "support");
        }

        stream.Position = 0;
        return stream;
    }

    private static void WriteEntry(ZipArchive zip, string name, string contents)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name);
        using (StreamWriter writer = new StreamWriter(entry.Open(), Encoding.UTF8))
            writer.Write(contents);
    }

    private static string TestRoot()
    {
        string root = Path.Combine(
            @"D:\AI\Runtimes\Evanesco\Temp",
            "Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static string Marker()
    {
        return "marker-" + Guid.NewGuid().ToString("N") + ".txt";
    }

    private static bool FindMarkerInForDeletion(string marker)
    {
        foreach (string file in Directory.GetFiles(
            @"D:\fordeletion",
            marker,
            SearchOption.AllDirectories))
        {
            if (File.Exists(file))
                return true;
        }

        return false;
    }

    private static void RuntimeExtractionTest()
    {
        string root = TestRoot();
        string runtimeDirectory;
        string marker = Marker();

        using (MemoryStream zip = RuntimeZip())
        using (ExifToolRuntime runtime = new ExifToolRuntime(zip, root))
        {
            runtimeDirectory = runtime.RuntimeDirectory;
            File.WriteAllText(Path.Combine(runtimeDirectory, marker), "cleanup proof");
            Equal("runtime executable rename", "exiftool.exe", Path.GetFileName(runtime.ExecutablePath));
            True("runtime executable extracted", File.Exists(runtime.ExecutablePath));
            True(
                "runtime companion extracted",
                File.Exists(Path.Combine(runtime.RuntimeDirectory, "exiftool_files", "config.txt")));
            True(
                "runtime unique directory",
                runtime.RuntimeDirectory.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(runtime.RuntimeDirectory, root, StringComparison.OrdinalIgnoreCase));
        }

        True("runtime removed from active root", !Directory.Exists(runtimeDirectory));
        True("runtime cleanup moved to fordeletion", FindMarkerInForDeletion(marker));
    }

    private static void ZipSlipTest()
    {
        string root = TestRoot();
        string escaped = Path.Combine(root, "escaped.txt");

        using (MemoryStream stream = new MemoryStream())
        {
            using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                WriteEntry(zip, "../escaped.txt", "bad");
            stream.Position = 0;

            Throws<InvalidDataException>(
                "runtime rejects zip slip",
                delegate
                {
                    using (ExifToolRuntime runtime = new ExifToolRuntime(stream, root))
                    {
                    }
                });
        }

        True("zip slip writes nothing outside runtime", !File.Exists(escaped));
        Equal("failed extraction leaves no active runtime", "0", Directory.GetDirectories(root, "Evanesco-*").Length.ToString());
    }

    private static void DefaultRuntimeRootTest()
    {
        string prior = Environment.GetEnvironmentVariable("EVANESCO_RUNTIME_ROOT");
        try
        {
            Environment.SetEnvironmentVariable("EVANESCO_RUNTIME_ROOT", null);
            Equal(
                "portable default runtime root",
                Path.Combine(Path.GetTempPath(), "Evanesco"),
                ExifToolRuntime.GetDefaultRuntimeRoot());

            Environment.SetEnvironmentVariable("EVANESCO_RUNTIME_ROOT", @"D:\AI\Runtimes\Evanesco\Temp");
            Equal(
                "development runtime override",
                @"D:\AI\Runtimes\Evanesco\Temp",
                ExifToolRuntime.GetDefaultRuntimeRoot());
        }
        finally
        {
            Environment.SetEnvironmentVariable("EVANESCO_RUNTIME_ROOT", prior);
        }
    }

    private static void StaleRuntimeTest()
    {
        string root = TestRoot();
        string stale = Path.Combine(root, "Evanesco-stale");
        string marker = Marker();
        Directory.CreateDirectory(stale);
        File.WriteAllText(Path.Combine(stale, marker), "stale proof");

        using (MemoryStream zip = RuntimeZip())
        using (ExifToolRuntime runtime = new ExifToolRuntime(zip, root))
            True("new runtime survives stale cleanup", Directory.Exists(runtime.RuntimeDirectory));

        True("stale runtime removed from active root", !Directory.Exists(stale));
        True("stale runtime moved to fordeletion", FindMarkerInForDeletion(marker));
    }

    private static void RunnerDualStreamTest()
    {
        string script = Path.Combine(
            @"D:\fordeletion",
            "Evanesco.Runner." + Guid.NewGuid().ToString("N") + ".cmd");
        File.WriteAllText(
            script,
            "@echo off\r\n"
            + "for /L %%i in (1,1,12000) do (\r\n"
            + "  echo OUT-%%i\r\n"
            + "  echo ERR-%%i 1>&2\r\n"
            + ")\r\n"
            + "exit /b 7\r\n");

        Task<ExifToolResult> task = ExifToolRunner.RunAsync(
            Environment.GetEnvironmentVariable("ComSpec"),
            "/d /c " + Core.QuoteWindowsArgument(script));

        True("runner drains large dual streams without deadlock", task.Wait(TimeSpan.FromSeconds(20)));
        if (!task.IsCompleted)
            return;

        ExifToolResult result = task.Result;
        Equal("runner returns exit code", "7", result.ExitCode.ToString());
        True("runner captures stdout", result.Output.Contains("OUT-12000"));
        True("runner captures stderr", result.Output.Contains("ERR-12000"));
    }

    public static int Main()
    {
        Equal(
            "Windows argument quoting",
            "\"C:\\Media Files\\trailing\\\\\"",
            Core.QuoteWindowsArgument("C:\\Media Files\\trailing\\"));

        string file = Path.GetFullPath(Path.Combine("tests", "Tests.cs"));
        Equal(
            "file arguments",
            "-api LargeFileSupport=1 -all= -QuickTime:CreateDate= -QuickTime:ModifyDate= -TrackCreateDate= -TrackModifyDate= -MediaCreateDate= -MediaModifyDate= -overwrite_original " + Core.QuoteWindowsArgument(file),
            Core.BuildExifToolArguments(file));

        string folder = Path.GetFullPath("src");
        Equal(
            "folder recursive arguments",
            "-api LargeFileSupport=1 -all= -QuickTime:CreateDate= -QuickTime:ModifyDate= -TrackCreateDate= -TrackModifyDate= -MediaCreateDate= -MediaModifyDate= -overwrite_original -r " + Core.QuoteWindowsArgument(folder),
            Core.BuildExifToolArguments(folder));

        string missing = Path.GetFullPath(Path.Combine("tests", "missing-" + Guid.NewGuid().ToString("N")));
        Throws<ArgumentException>(
            "invalid path",
            delegate { Core.BuildExifToolArguments(missing); });

        RuntimeExtractionTest();
        ZipSlipTest();
        DefaultRuntimeRootTest();
        StaleRuntimeTest();
        RunnerDualStreamTest();

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
