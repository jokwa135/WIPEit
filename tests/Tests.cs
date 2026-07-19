using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using Evanesco;

internal static class Tests
{
    private static int failures;

    private const string MediaExcludes =
        "--ext mp4 --ext m4v --ext mov --ext 3gp --ext 3g2 --ext mkv "
        + "--ext webm --ext avi --ext wmv --ext flv --ext mpg --ext mpeg "
        + "--ext ts --ext mts --ext m2ts --ext mp3 --ext m4a --ext m4b "
        + "--ext aac --ext flac --ext ogg --ext oga --ext opus --ext wav "
        + "--ext wma --ext aiff --ext aif --ext mka ";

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

    private static MemoryStream ExifToolZip()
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

    private static MemoryStream FFmpegZip()
    {
        MemoryStream stream = new MemoryStream();
        using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            WriteEntry(zip, "ffmpeg.exe", "tool");
            WriteEntry(zip, "LICENSE.txt", "license");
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

        using (MemoryStream exifToolZip = ExifToolZip())
        using (MemoryStream ffmpegZip = FFmpegZip())
        using (ToolRuntime runtime = new ToolRuntime(exifToolZip, ffmpegZip, root))
        {
            runtimeDirectory = runtime.RuntimeDirectory;
            File.WriteAllText(Path.Combine(runtimeDirectory, marker), "cleanup proof");
            Equal("runtime exiftool rename", "exiftool.exe", Path.GetFileName(runtime.ExifToolPath));
            True("runtime exiftool extracted", File.Exists(runtime.ExifToolPath));
            Equal("runtime ffmpeg located", "ffmpeg.exe", Path.GetFileName(runtime.FFmpegPath));
            True("runtime ffmpeg extracted", File.Exists(runtime.FFmpegPath));
            True(
                "runtime companion extracted",
                File.Exists(Path.Combine(
                    runtime.RuntimeDirectory, "exiftool", "exiftool_files", "config.txt")));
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
        using (MemoryStream ffmpegZip = FFmpegZip())
        {
            using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                WriteEntry(zip, "../escaped.txt", "bad");
            stream.Position = 0;

            Throws<InvalidDataException>(
                "runtime rejects zip slip",
                delegate
                {
                    using (ToolRuntime runtime = new ToolRuntime(stream, ffmpegZip, root))
                    {
                    }
                });
        }

        True("zip slip writes nothing outside runtime", !File.Exists(escaped));
        Equal("failed extraction leaves no active runtime", "0", Directory.GetDirectories(root, "Evanesco-*").Length.ToString());
    }

    private static void MissingFFmpegTest()
    {
        string root = TestRoot();

        using (MemoryStream exifToolZip = ExifToolZip())
        using (MemoryStream emptyZip = new MemoryStream())
        {
            using (ZipArchive zip = new ZipArchive(emptyZip, ZipArchiveMode.Create, true))
                WriteEntry(zip, "README.txt", "no tool");
            emptyZip.Position = 0;

            Throws<InvalidDataException>(
                "runtime rejects ffmpeg zip without ffmpeg.exe",
                delegate
                {
                    using (ToolRuntime runtime = new ToolRuntime(exifToolZip, emptyZip, root))
                    {
                    }
                });
        }

        Equal("failed ffmpeg extraction leaves no active runtime", "0", Directory.GetDirectories(root, "Evanesco-*").Length.ToString());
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
                ToolRuntime.GetDefaultRuntimeRoot());

            Environment.SetEnvironmentVariable("EVANESCO_RUNTIME_ROOT", @"D:\AI\Runtimes\Evanesco\Temp");
            Equal(
                "development runtime override",
                @"D:\AI\Runtimes\Evanesco\Temp",
                ToolRuntime.GetDefaultRuntimeRoot());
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

        using (MemoryStream exifToolZip = ExifToolZip())
        using (MemoryStream ffmpegZip = FFmpegZip())
        using (ToolRuntime runtime = new ToolRuntime(exifToolZip, ffmpegZip, root))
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

        Task<ToolResult> task = ToolRunner.RunAsync(
            Environment.GetEnvironmentVariable("ComSpec"),
            "/d /c " + Core.QuoteWindowsArgument(script));

        True("runner drains large dual streams without deadlock", task.Wait(TimeSpan.FromSeconds(20)));
        if (!task.IsCompleted)
            return;

        ToolResult result = task.Result;
        Equal("runner returns exit code", "7", result.ExitCode.ToString());
        True("runner captures stdout", result.Output.Contains("OUT-12000"));
        True("runner captures stderr", result.Output.Contains("ERR-12000"));
    }

    private static void MediaRoutingTest()
    {
        True("mp4 routed to ffmpeg", Core.IsFFmpegFile(@"C:\clips\Movie.MP4"));
        True("mkv routed to ffmpeg", Core.IsFFmpegFile(@"C:\clips\show.mkv"));
        True("mp3 routed to ffmpeg", Core.IsFFmpegFile(@"C:\music\song.mp3"));
        True("flac routed to ffmpeg", Core.IsFFmpegFile("album.flac"));
        True("jpg stays with exiftool", !Core.IsFFmpegFile(@"C:\photos\image.jpg"));
        True("pdf stays with exiftool", !Core.IsFFmpegFile("report.pdf"));
        True("extensionless stays with exiftool", !Core.IsFFmpegFile(@"C:\files\noext"));

        string input = Path.GetFullPath(Path.Combine("tests", "Tests.cs"));
        string output = input + ".out";
        Equal(
            "ffmpeg strip arguments",
            "-hide_banner -nostdin -loglevel error -y "
            + "-i " + Core.QuoteWindowsArgument(input) + " "
            + "-map 0:V? -map 0:a? -map 0:s? "
            + "-map_metadata -1 -map_chapters -1 "
            + "-c copy "
            + "-fflags +bitexact -flags:v +bitexact -flags:a +bitexact "
            + Core.QuoteWindowsArgument(output),
            Core.BuildFFmpegArguments(input, output));

        string missing = Path.GetFullPath(Path.Combine("tests", "missing-" + Guid.NewGuid().ToString("N") + ".mp4"));
        Throws<ArgumentException>(
            "ffmpeg arguments reject missing input",
            delegate { Core.BuildFFmpegArguments(missing, missing + ".out"); });

        Equal(
            "ffmpeg temp path keeps extension",
            @"D:\clips\holiday.evanesco-tmp.mp4",
            Core.BuildFFmpegTempPath(@"D:\clips\holiday.mp4"));
    }

    private static void RewriteBuilderTest()
    {
        RewriteProfile generic = Rewrite.Generic();
        Equal("generic make", "Apple", generic.Make);
        Equal("generic model", "iPhone 13", generic.Model);
        Equal("generic date", "2020:01:01 12:00:00", generic.DateTimeExif);
        True("generic has no gps", !generic.GpsLat.HasValue && !generic.GpsLon.HasValue);

        Equal("iso date conversion", "2020-01-01T12:00:00", Rewrite.ToIsoDate("2020:01:01 12:00:00"));
        Equal("iso date passthrough on bad input", "not-a-date", Rewrite.ToIsoDate("not-a-date"));
        Equal("iso6709 location", "+37.7749-122.4194/", Rewrite.LocationIso6709(37.7749, -122.4194));
        Equal("iso6709 southern hemisphere", "-33.8688+151.2093/", Rewrite.LocationIso6709(-33.8688, 151.2093));

        RewriteProfile full = new RewriteProfile
        {
            Make = "Contoso",
            Model = "Cam X1",
            Software = "9.9",
            DateTimeExif = "2019:05:06 07:08:09",
            GpsLat = 37.7749,
            GpsLon = -122.4194,
            Artist = "A Person",
            Copyright = "No One"
        };

        string file = Path.GetFullPath(Path.Combine("tests", "Tests.cs"));
        Equal(
            "rewrite exiftool arguments",
            "-api LargeFileSupport=1 -all= "
            + "-QuickTime:CreateDate= -QuickTime:ModifyDate= "
            + "-TrackCreateDate= -TrackModifyDate= "
            + "-MediaCreateDate= -MediaModifyDate= "
            + "\"-Make=Contoso\" \"-Model=Cam X1\" \"-Software=9.9\" "
            + "\"-DateTimeOriginal=2019:05:06 07:08:09\" \"-CreateDate=2019:05:06 07:08:09\" \"-ModifyDate=2019:05:06 07:08:09\" "
            + "\"-GPSLatitude=37.7749\" \"-GPSLatitudeRef=N\" \"-GPSLongitude=122.4194\" \"-GPSLongitudeRef=W\" "
            + "\"-Artist=A Person\" \"-XMP:Creator=A Person\" "
            + "\"-Copyright=No One\" \"-XMP:Rights=No One\" "
            + "-overwrite_original " + Core.QuoteWindowsArgument(file),
            Rewrite.BuildExifToolArguments(file, full));

        string output = file + ".out";
        Equal(
            "rewrite ffmpeg arguments",
            "-hide_banner -nostdin -loglevel error -y "
            + "-i " + Core.QuoteWindowsArgument(file) + " "
            + "-map 0:V? -map 0:a? -map 0:s? "
            + "-map_metadata -1 -map_chapters -1 "
            + "-metadata \"make=Contoso\" -metadata \"model=Cam X1\" -metadata \"software=9.9\" "
            + "-metadata \"creation_time=2019-05-06T07:08:09Z\" "
            + "-metadata \"artist=A Person\" -metadata \"copyright=No One\" "
            + "-metadata \"location=+37.7749-122.4194/\" "
            + "-c copy -fflags +bitexact -flags:v +bitexact -flags:a +bitexact "
            + Core.QuoteWindowsArgument(output),
            Rewrite.BuildFFmpegArguments(file, output, full));

        RewriteProfile partial = new RewriteProfile { Make = "OnlyMake" };
        Equal(
            "rewrite exiftool skips empty fields",
            "-api LargeFileSupport=1 -all= "
            + "-QuickTime:CreateDate= -QuickTime:ModifyDate= "
            + "-TrackCreateDate= -TrackModifyDate= "
            + "-MediaCreateDate= -MediaModifyDate= "
            + "\"-Make=OnlyMake\" "
            + "-overwrite_original " + Core.QuoteWindowsArgument(file),
            Rewrite.BuildExifToolArguments(file, partial));
    }

    private static void FileSystemScrubTest()
    {
        string root = TestRoot();
        string file = Path.Combine(root, "scrub-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(file, "payload");
        File.SetLastWriteTimeUtc(file, new DateTime(2024, 6, 1, 8, 30, 0, DateTimeKind.Utc));

        // RemoveZoneIdentifier must not throw when no stream is present; the
        // real Zone.Identifier round-trip is covered in integration.ps1.
        True("zone removal is a safe no-op when absent", !FileSystemScrub.RemoveZoneIdentifier(file));

        FileSystemScrub.Scrub(file);

        Equal(
            "creation timestamp neutralized",
            FileSystemScrub.NeutralTimestampUtc.ToString("o"),
            File.GetCreationTimeUtc(file).ToString("o"));
        Equal(
            "modified timestamp neutralized",
            FileSystemScrub.NeutralTimestampUtc.ToString("o"),
            File.GetLastWriteTimeUtc(file).ToString("o"));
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
            "folder recursive arguments exclude ffmpeg formats",
            "-api LargeFileSupport=1 -all= -QuickTime:CreateDate= -QuickTime:ModifyDate= -TrackCreateDate= -TrackModifyDate= -MediaCreateDate= -MediaModifyDate= -overwrite_original " + MediaExcludes + "-r " + Core.QuoteWindowsArgument(folder),
            Core.BuildExifToolArguments(folder));

        Equal(
            "directory excludes cover ffmpeg formats",
            MediaExcludes,
            Core.BuildExifToolDirectoryExcludes());

        string missing = Path.GetFullPath(Path.Combine("tests", "missing-" + Guid.NewGuid().ToString("N")));
        Throws<ArgumentException>(
            "invalid path",
            delegate { Core.BuildExifToolArguments(missing); });

        MediaRoutingTest();
        RewriteBuilderTest();
        FileSystemScrubTest();
        RuntimeExtractionTest();
        ZipSlipTest();
        MissingFFmpegTest();
        DefaultRuntimeRootTest();
        StaleRuntimeTest();
        RunnerDualStreamTest();

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
