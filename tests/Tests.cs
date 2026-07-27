using System;
using System.Collections.Generic;
using System.Globalization;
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
        + "--ext wma --ext aiff --ext aif --ext mka "
        + "--ext docx --ext docm --ext dotx --ext dotm "
        + "--ext xlsx --ext xlsm --ext xltx --ext xltm "
        + "--ext pptx --ext pptm --ext potx --ext potm --ext ppsx --ext ppsm "
        + "--ext odt --ext ods --ext odp --ext odg --ext odf "
        + "--ext ott --ext ots --ext otp ";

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

    private static MemoryStream QpdfZip()
    {
        MemoryStream stream = new MemoryStream();
        using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            WriteEntry(zip, "qpdf.exe", "tool");
            WriteEntry(zip, "qpdf30.dll", "library");
            WriteEntry(zip, "LICENSE.html", "license");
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
            WriteEntry(zip, "ffprobe.exe", "probe");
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
        using (MemoryStream qpdfZip = QpdfZip())
        using (ToolRuntime runtime = new ToolRuntime(exifToolZip, ffmpegZip, qpdfZip, root))
        {
            runtimeDirectory = runtime.RuntimeDirectory;
            File.WriteAllText(Path.Combine(runtimeDirectory, marker), "cleanup proof");
            Equal("runtime exiftool rename", "exiftool.exe", Path.GetFileName(runtime.ExifToolPath));
            True("runtime exiftool extracted", File.Exists(runtime.ExifToolPath));
            Equal("runtime ffmpeg located", "ffmpeg.exe", Path.GetFileName(runtime.FFmpegPath));
            True("runtime ffmpeg extracted", File.Exists(runtime.FFmpegPath));
            Equal("runtime ffprobe located", "ffprobe.exe", Path.GetFileName(runtime.FFprobePath));
            True("runtime ffprobe extracted", File.Exists(runtime.FFprobePath));
            Equal("runtime qpdf located", "qpdf.exe", Path.GetFileName(runtime.QpdfPath));
            True("runtime qpdf extracted", File.Exists(runtime.QpdfPath));
            // qpdf.exe is a launcher; its library must land beside it or the
            // process fails to start at all.
            True(
                "runtime qpdf library beside executable",
                File.Exists(Path.Combine(
                    Path.GetDirectoryName(runtime.QpdfPath), "qpdf30.dll")));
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
        using (MemoryStream qpdfZip = QpdfZip())
        {
            using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                WriteEntry(zip, "../escaped.txt", "bad");
            stream.Position = 0;

            Throws<InvalidDataException>(
                "runtime rejects zip slip",
                delegate
                {
                    using (ToolRuntime runtime =
                        new ToolRuntime(stream, ffmpegZip, qpdfZip, root))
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
        using (MemoryStream qpdfZip = QpdfZip())
        using (MemoryStream emptyZip = new MemoryStream())
        {
            using (ZipArchive zip = new ZipArchive(emptyZip, ZipArchiveMode.Create, true))
                WriteEntry(zip, "README.txt", "no tool");
            emptyZip.Position = 0;

            Throws<InvalidDataException>(
                "runtime rejects ffmpeg zip without ffmpeg.exe",
                delegate
                {
                    using (ToolRuntime runtime =
                        new ToolRuntime(exifToolZip, emptyZip, qpdfZip, root))
                    {
                    }
                });
        }

        Equal("failed ffmpeg extraction leaves no active runtime", "0", Directory.GetDirectories(root, "Evanesco-*").Length.ToString());

        string probeRoot = TestRoot();
        using (MemoryStream exifToolZip = ExifToolZip())
        using (MemoryStream qpdfZip = QpdfZip())
        using (MemoryStream ffmpegOnlyZip = new MemoryStream())
        {
            using (ZipArchive zip = new ZipArchive(ffmpegOnlyZip, ZipArchiveMode.Create, true))
            {
                WriteEntry(zip, "ffmpeg.exe", "tool");
                WriteEntry(zip, "LICENSE.txt", "license");
            }
            ffmpegOnlyZip.Position = 0;

            Throws<InvalidDataException>(
                "runtime rejects ffmpeg zip without ffprobe.exe",
                delegate
                {
                    using (ToolRuntime runtime =
                        new ToolRuntime(exifToolZip, ffmpegOnlyZip, qpdfZip, probeRoot))
                    {
                    }
                });
        }

        Equal("failed ffprobe extraction leaves no active runtime", "0", Directory.GetDirectories(probeRoot, "Evanesco-*").Length.ToString());

        string qpdfRoot = TestRoot();
        using (MemoryStream exifToolZip = ExifToolZip())
        using (MemoryStream ffmpegZip = FFmpegZip())
        using (MemoryStream noQpdfZip = new MemoryStream())
        {
            using (ZipArchive zip = new ZipArchive(noQpdfZip, ZipArchiveMode.Create, true))
                WriteEntry(zip, "LICENSE.html", "license");
            noQpdfZip.Position = 0;

            Throws<InvalidDataException>(
                "runtime rejects qpdf zip without qpdf.exe",
                delegate
                {
                    using (ToolRuntime runtime =
                        new ToolRuntime(exifToolZip, ffmpegZip, noQpdfZip, qpdfRoot))
                    {
                    }
                });
        }

        Equal("failed qpdf extraction leaves no active runtime", "0", Directory.GetDirectories(qpdfRoot, "Evanesco-*").Length.ToString());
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
        using (MemoryStream qpdfZip = QpdfZip())
        using (ToolRuntime runtime = new ToolRuntime(exifToolZip, ffmpegZip, qpdfZip, root))
            True("new runtime survives stale cleanup", Directory.Exists(runtime.RuntimeDirectory));

        True("stale runtime removed from active root", !Directory.Exists(stale));
        True("stale runtime moved to fordeletion", FindMarkerInForDeletion(marker));
    }

    private static void RetiredRuntimePurgeTest()
    {
        string retiredRoot = Path.Combine(
            @"D:\AI\Runtimes\Evanesco\Temp", "PurgeTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(retiredRoot);

        string prior = Environment.GetEnvironmentVariable("EVANESCO_FORDELETION_ROOT");
        try
        {
            Environment.SetEnvironmentVariable("EVANESCO_FORDELETION_ROOT", retiredRoot);

            // Two abandoned runtimes, each with content, plus an unrelated
            // folder that must survive.
            for (int i = 0; i < 2; i++)
            {
                string stale = Path.Combine(
                    retiredRoot, "Evanesco-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path.Combine(stale, "ffmpeg"));
                File.WriteAllText(Path.Combine(stale, "ffmpeg", "ffmpeg.exe"), "payload");
            }

            string unrelated = Path.Combine(retiredRoot, "SomethingElse");
            Directory.CreateDirectory(unrelated);
            File.WriteAllText(Path.Combine(unrelated, "keep.txt"), "not ours");

            Equal(
                "purge removes abandoned runtimes",
                "2",
                ToolRuntime.PurgeRetiredRuntimes().ToString());
            Equal(
                "purge leaves nothing of its own behind",
                "0",
                Directory.GetDirectories(retiredRoot, "Evanesco-*").Length.ToString());

            // The purge is scoped by name, so a misconfigured retirement root
            // cannot take unrelated files with it.
            True("purge spares unrelated folders", Directory.Exists(unrelated));
            True("purge spares unrelated files",
                File.Exists(Path.Combine(unrelated, "keep.txt")));

            // Running against an empty root must be a no-op, not an error.
            Equal("purge is idempotent", "0", ToolRuntime.PurgeRetiredRuntimes().ToString());
        }
        finally
        {
            Environment.SetEnvironmentVariable("EVANESCO_FORDELETION_ROOT", prior);
        }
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
            "ffmpeg strip arguments strip h264 sei",
            "-hide_banner -nostdin -loglevel error -y "
            + "-i " + Core.QuoteWindowsArgument(input) + " "
            + "-map 0:V? -map 0:a? -map 0:s? "
            + "-map_metadata -1 -map_chapters -1 "
            + "-c copy "
            + "-bsf:v filter_units=remove_types=6 "
            + "-fflags +bitexact -flags:v +bitexact -flags:a +bitexact "
            + Core.QuoteWindowsArgument(output),
            Core.BuildFFmpegArguments(input, output, "h264"));

        Equal(
            "ffmpeg strip arguments leave hevc slices intact",
            "-hide_banner -nostdin -loglevel error -y "
            + "-i " + Core.QuoteWindowsArgument(input) + " "
            + "-map 0:V? -map 0:a? -map 0:s? "
            + "-map_metadata -1 -map_chapters -1 "
            + "-c copy "
            + "-fflags +bitexact -flags:v +bitexact -flags:a +bitexact "
            + Core.QuoteWindowsArgument(output),
            Core.BuildFFmpegArguments(input, output, "hevc"));

        string missing = Path.GetFullPath(Path.Combine("tests", "missing-" + Guid.NewGuid().ToString("N") + ".mp4"));
        Throws<ArgumentException>(
            "ffmpeg arguments reject missing input",
            delegate { Core.BuildFFmpegArguments(missing, missing + ".out", "h264"); });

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
            + "-c copy -bsf:v filter_units=remove_types=6 -movflags use_metadata_tags "
            + "-fflags +bitexact -flags:v +bitexact -flags:a +bitexact "
            + Core.QuoteWindowsArgument(output),
            Rewrite.BuildFFmpegArguments(file, output, full, "h264"));

        // Without use_metadata_tags the MP4 muxer silently drops make, model,
        // and software, which made Generic mode a near no-op on video.
        True(
            "rewrite ffmpeg arguments carry use_metadata_tags",
            Rewrite.BuildFFmpegArguments(file, output, full, null)
                .Contains("-movflags use_metadata_tags"));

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

    private static void CodecProbeTest()
    {
        Equal("probe reads h264", "h264", Core.ParseVideoCodec("h264\r\n"));
        Equal("probe reads hevc", "hevc", Core.ParseVideoCodec("hevc\n"));
        Equal("probe normalizes case", "h264", Core.ParseVideoCodec("H264"));
        True("probe returns null for audio only (no output)", Core.ParseVideoCodec("") == null);
        True("probe returns null for null output", Core.ParseVideoCodec(null) == null);
        True("probe returns null for whitespace only", Core.ParseVideoCodec("   \r\n") == null);

        // An ffprobe failure lands on the same stream as the codec name, so
        // anything that is not a bare token must not be mistaken for a codec.
        True(
            "probe returns null for error text",
            Core.ParseVideoCodec("No such file or directory") == null);
        True(
            "probe returns null for diagnostic punctuation",
            Core.ParseVideoCodec("Invalid data found when processing input.") == null);

        Equal(
            "sei filter applied to h264",
            "-bsf:v filter_units=remove_types=6 ",
            Core.BuildSeiFilterArgument("h264"));
        Equal("sei filter skipped for hevc", "", Core.BuildSeiFilterArgument("hevc"));
        Equal("sei filter skipped for unknown codec", "", Core.BuildSeiFilterArgument(null));

        True("mp4 needs codec probe", Core.NeedsCodecProbe(@"C:\clips\a.mp4"));
        True("mkv needs codec probe", Core.NeedsCodecProbe(@"C:\clips\a.mkv"));
        True("m4a still probed (can hold video)", Core.NeedsCodecProbe(@"C:\music\a.m4a"));
        True("mp3 skips codec probe", !Core.NeedsCodecProbe(@"C:\music\a.mp3"));
        True("flac skips codec probe", !Core.NeedsCodecProbe(@"C:\music\a.flac"));
        True("jpg skips codec probe", !Core.NeedsCodecProbe(@"C:\photos\a.jpg"));

        string file = Path.GetFullPath(Path.Combine("tests", "Tests.cs"));
        Equal(
            "ffprobe arguments",
            "-v error -select_streams v:0 "
            + "-show_entries stream=codec_name "
            + "-of default=noprint_wrappers=1:nokey=1 "
            + Core.QuoteWindowsArgument(file),
            Core.BuildFFprobeArguments(file));

        string missingProbe = Path.GetFullPath(
            Path.Combine("tests", "missing-" + Guid.NewGuid().ToString("N") + ".mp4"));
        Throws<ArgumentException>(
            "ffprobe arguments reject missing input",
            delegate { Core.BuildFFprobeArguments(missingProbe); });
    }

    private static void EncodeTest()
    {
        string probe = "codec_name=h264\r\nwidth=1920\r\nheight=1080\r\n"
            + "pix_fmt=yuv420p10le\r\ncolor_transfer=smpte2084\r\nduration=12.500000\r\n";
        MediaInfo info = Encode.ParseMediaInfo(probe);
        Equal("media info codec", "h264", info.VideoCodec);
        Equal("media info width", "1920", info.Width.ToString());
        Equal("media info height", "1080", info.Height.ToString());
        Equal("media info duration", "12.5", info.DurationSeconds.ToString(CultureInfo.InvariantCulture));
        True("media info has video", info.HasVideo);
        True("media info detects 10-bit", info.IsTenBit);
        True("media info detects hdr", info.IsHdr);

        MediaInfo sdr = Encode.ParseMediaInfo(
            "codec_name=h264\r\nwidth=640\r\nheight=360\r\npix_fmt=yuv420p\r\n"
            + "color_transfer=unknown\r\nduration=2.000000\r\n");
        True("unknown transfer is not hdr", !sdr.IsHdr);
        True("8-bit not reported as 10-bit", !sdr.IsTenBit);
        Equal("sdr pixel format", "yuv420p", Encode.PixelFormatFor(sdr));
        Equal("10-bit preserved", "yuv420p10le", Encode.PixelFormatFor(info));

        MediaInfo audioOnly = Encode.ParseMediaInfo("duration=61.000000\r\n");
        True("audio only has no video", !audioOnly.HasVideo);
        Equal("audio only duration", "61", audioOnly.DurationSeconds.ToString(CultureInfo.InvariantCulture));

        Equal("even rounding trims odd", "1918", Encode.MakeEven(1919).ToString());
        Equal("even rounding keeps even", "1920", Encode.MakeEven(1920).ToString());

        // Standard never re-encodes, so it contributes no filters.
        Equal(
            "standard tier has no filter",
            "",
            Encode.BuildVideoFilter(sdr, new EncodeOptions { Tier = EncodeTier.Standard }));

        Equal(
            "deep tier applies zoom only",
            "crop=634:356",
            Encode.BuildVideoFilter(
                sdr,
                new EncodeOptions { Tier = EncodeTier.Deep, ZoomPercent = 1.0 }));

        Equal(
            "maximum tier adds denoise and downscale",
            "crop=1900:1068,hqdn3d=8:6:12:9,scale=-2:534:flags=lanczos",
            Encode.BuildVideoFilter(
                info,
                new EncodeOptions { Tier = EncodeTier.Maximum, ZoomPercent = 1.0 }));

        // A 720p source must still downscale: after the 1% zoom it lands at
        // 356, which an over-tight floor would silently skip.
        MediaInfo hd720 = Encode.ParseMediaInfo(
            "codec_name=h264\r\nwidth=1280\r\nheight=720\r\npix_fmt=yuv420p\r\nduration=5.0\r\n");
        Equal(
            "maximum tier downscales 720p",
            "crop=1266:712,hqdn3d=8:6:12:9,scale=-2:356:flags=lanczos",
            Encode.BuildVideoFilter(
                hd720,
                new EncodeOptions { Tier = EncodeTier.Maximum, ZoomPercent = 1.0 }));

        // Restore scales back up inside the same chain, so the detail the
        // downscale discarded stays gone while the frame regains its size for
        // the cost of a single encode.
        Equal(
            "restore returns to source size",
            "crop=1900:1068,hqdn3d=8:6:12:9,scale=-2:534:flags=lanczos,"
            + "scale=1920:1080:flags=lanczos",
            Encode.BuildVideoFilter(
                info,
                new EncodeOptions
                {
                    Tier = EncodeTier.Maximum,
                    ZoomPercent = 1.0,
                    RestoreResolution = true
                }));

        // With a crop the source size would stretch the picture, so restore
        // targets the post-crop size instead.
        Equal(
            "restore respects crop aspect",
            "crop=1600:900:0:0,crop=1584:890,hqdn3d=8:6:12:9,"
            + "scale=-2:444:flags=lanczos,scale=1584:890:flags=lanczos",
            Encode.BuildVideoFilter(
                info,
                new EncodeOptions
                {
                    Tier = EncodeTier.Maximum,
                    ZoomPercent = 1.0,
                    RestoreResolution = true,
                    Crop = new CropRegion { Width = 1600, Height = 900, X = 0, Y = 0 }
                }));

        // Deep never downscales, so there is nothing to restore.
        Equal(
            "restore is inert on deep tier",
            "crop=1900:1068",
            Encode.BuildVideoFilter(
                info,
                new EncodeOptions
                {
                    Tier = EncodeTier.Deep,
                    ZoomPercent = 1.0,
                    RestoreResolution = true
                }));

        // Below the floor the downscale is dropped rather than producing an
        // unusably small clip.
        MediaInfo small = Encode.ParseMediaInfo(
            "codec_name=h264\r\nwidth=640\r\nheight=360\r\npix_fmt=yuv420p\r\nduration=5.0\r\n");
        Equal(
            "maximum tier skips downscale below floor",
            "crop=634:356,hqdn3d=8:6:12:9",
            Encode.BuildVideoFilter(
                small,
                new EncodeOptions { Tier = EncodeTier.Maximum, ZoomPercent = 1.0 }));

        Equal(
            "crop precedes zoom",
            "crop=1280:600:100:200,crop=1266:594",
            Encode.BuildVideoFilter(
                info,
                new EncodeOptions
                {
                    Tier = EncodeTier.Deep,
                    ZoomPercent = 1.0,
                    Crop = new CropRegion { Width = 1280, Height = 600, X = 100, Y = 200 }
                }));

        // An oversized region must be clamped rather than passed to ffmpeg.
        CropRegion clamped = Encode.ClampCrop(
            new CropRegion { Width = 9999, Height = 9999, X = 10, Y = 20 }, 640, 360);
        Equal("clamped crop width", "630", clamped.Width.ToString());
        Equal("clamped crop height", "340", clamped.Height.ToString());
        True("crop off frame is dropped",
            Encode.ClampCrop(new CropRegion { Width = 2, Height = 2, X = 640, Y = 360 }, 640, 360) == null);

        Equal("deep crf", "18", Encode.ConstantRateFactorFor(EncodeTier.Deep).ToString());
        Equal("maximum crf", "20", Encode.ConstantRateFactorFor(EncodeTier.Maximum).ToString());

        // out_time_ms is microseconds despite the name.
        Equal(
            "progress parses microseconds",
            "1.5",
            Encode.ParseProgressSeconds("out_time_ms=1500000").ToString(CultureInfo.InvariantCulture));
        Equal(
            "progress ignores other keys",
            "-1",
            Encode.ParseProgressSeconds("frame=42").ToString(CultureInfo.InvariantCulture));
        // Without this the bar stops on the last timed sample, which is almost
        // never exactly 100 -- the cause of the title sticking at 99%.
        True("progress end is recognised", Encode.IsProgressEnd("progress=end"));
        True("progress end tolerates trailing newline", Encode.IsProgressEnd("progress=end\r"));
        True("progress continue is not end", !Encode.IsProgressEnd("progress=continue"));
        True("null is not progress end", !Encode.IsProgressEnd(null));

        Equal("progress percent midpoint", "50", Encode.ProgressPercent(5, 10).ToString());
        Equal("progress percent clamps high", "100", Encode.ProgressPercent(99, 10).ToString());
        Equal("progress percent guards zero duration", "0", Encode.ProgressPercent(5, 0).ToString());

        string file = Path.GetFullPath(Path.Combine("tests", "Tests.cs"));
        string encoded = Encode.BuildFFmpegArguments(
            file, file + ".out", sdr,
            new EncodeOptions { Tier = EncodeTier.Deep, ZoomPercent = 1.0 }, null);
        True("encode strips source metadata", encoded.Contains("-map_metadata -1"));
        True("encode strips its own sei", encoded.Contains("-bsf:v filter_units=remove_types=6"));
        True("encode emits progress", encoded.Contains("-progress pipe:1"));
        True("encode carries use_metadata_tags", encoded.Contains("-movflags use_metadata_tags+faststart"));
        True("encode sets crf 18", encoded.Contains("-crf 18"));
        True("encode keeps 8-bit for sdr source", encoded.Contains("-pix_fmt yuv420p "));
        True("encode omits hdr tags for sdr", !encoded.Contains("-color_trc"));

        string hdrEncoded = Encode.BuildFFmpegArguments(
            file, file + ".out", info,
            new EncodeOptions { Tier = EncodeTier.Maximum, ZoomPercent = 1.0 }, null);
        True("encode preserves 10-bit", hdrEncoded.Contains("-pix_fmt yuv420p10le"));
        True("encode sets high10 profile", hdrEncoded.Contains("-profile:v high10"));
        True("encode carries hdr transfer", hdrEncoded.Contains("-color_trc smpte2084"));

        RewriteProfile profile = Rewrite.Generic();
        string stamped = Encode.BuildFFmpegArguments(
            file, file + ".out", sdr,
            new EncodeOptions { Tier = EncodeTier.Deep }, profile);
        True("encode stamps profile make", stamped.Contains("-metadata \"make=Apple\""));
        True("encode stamps profile model", stamped.Contains("-metadata \"model=iPhone 13\""));

        Throws<ArgumentException>(
            "encode rejects standard tier",
            delegate
            {
                Encode.BuildFFmpegArguments(
                    file, file + ".out", sdr,
                    new EncodeOptions { Tier = EncodeTier.Standard }, null);
            });

        Equal(
            "ffprobe info arguments",
            "-v error -select_streams v:0 "
            + "-show_entries stream=codec_name,pix_fmt,width,height,color_transfer:format=duration "
            + "-of default=noprint_wrappers=1 "
            + Core.QuoteWindowsArgument(file),
            Encode.BuildFFprobeInfoArguments(file));
    }

    private static void CleanModelTest()
    {
        // Safe defaults: the automatic tier is on, every tier that removes
        // content or risks the file is off until asked for.
        CleanOptions options = new CleanOptions();
        True("output defaults to in place", options.Output == OutputMode.InPlace);
        // Content-level document options are unimplemented, so none of them may
        // default to on -- an option that claims to act and does not is worse
        // than no option at all.
        True("cropped image data off until implemented",
            !options.Documents.RemoveCroppedImageData);
        True("tracked changes off by default", !options.Documents.AcceptTrackedChanges);
        True("comments off by default", !options.Documents.RemoveComments);
        True("speaker notes off by default", !options.Documents.RemoveSpeakerNotes);
        True("hidden sheets off by default", !options.Documents.RemoveHiddenSheets);
        True("no destructive option by default", !options.Documents.AnyDestructive);
        True("zone identifier cleared by default", options.FileSystem.ClearZoneIdentifier);
        True("timestamps reset by default", options.FileSystem.ResetTimestamps);
        True("filename left alone by default", !options.FileSystem.NeutralizeFileName);
        True("verification on by default", options.Verify);

        // The interlock: a setting labelled "may break the file" must never be
        // able to destroy the only copy.
        options.ApplySafetyInterlock();
        True("safe options stay in place", options.Output == OutputMode.InPlace);

        CleanOptions destructive = new CleanOptions();
        destructive.Documents.RemoveHiddenSheets = true;
        True("hidden sheets counts as destructive", destructive.Documents.AnyDestructive);
        destructive.ApplySafetyInterlock();
        True("destructive option forces copy", destructive.Output == OutputMode.Copy);

        CleanOptions objects = new CleanOptions();
        objects.Documents.RemoveEmbeddedObjects = true;
        objects.ApplySafetyInterlock();
        True("embedded objects force copy", objects.Output == OutputMode.Copy);

        CleanOptions forms = new CleanOptions();
        forms.Documents.FlattenPdfForms = true;
        forms.ApplySafetyInterlock();
        True("form flattening forces copy", forms.Output == OutputMode.Copy);

        // Content-removing options are irreversible but cannot break the file,
        // so they do not trip the interlock.
        CleanOptions contentOnly = new CleanOptions();
        contentOnly.Documents.RemoveComments = true;
        contentOnly.Documents.AcceptTrackedChanges = true;
        True("content removal is not destructive", !contentOnly.Documents.AnyDestructive);
        contentOnly.ApplySafetyInterlock();
        True("content removal stays in place", contentOnly.Output == OutputMode.InPlace);

        // Presets must never silently enable something that can break a file.
        CleanOptions quick = CleanPresets.Build(CleanPreset.Quick);
        True("quick is lossless", quick.Encode.Tier == EncodeTier.Standard);
        True("quick stays in place", quick.Output == OutputMode.InPlace);
        True("quick is not destructive", !quick.Documents.AnyDestructive);
        // Quick must not rebuild PDFs: that drops outlines and attachments,
        // which is a content change the lossless preset should never make.
        True("quick leaves pdfs alone", !quick.Documents.RewritePdf);

        CleanOptions thorough = CleanPresets.Build(CleanPreset.Thorough);
        True("thorough re-encodes video", thorough.Encode.Tier == EncodeTier.Deep);
        True("thorough normalizes jpeg", thorough.NormalizeEncoderFingerprints);
        True("thorough clears all streams", thorough.FileSystem.ClearAllAlternateStreams);
        True("thorough writes to a copy", thorough.Output == OutputMode.Copy);
        True("thorough rebuilds pdfs", thorough.Documents.RewritePdf);
        True("thorough is not destructive", !thorough.Documents.AnyDestructive);

        CleanOptions maximum = CleanPresets.Build(CleanPreset.Maximum);
        True("maximum uses the maximum tier", maximum.Encode.Tier == EncodeTier.Maximum);
        True("maximum restores resolution", maximum.Encode.RestoreResolution);
        True("maximum writes to a copy", maximum.Output == OutputMode.Copy);
        True("maximum is still not destructive", !maximum.Documents.AnyDestructive);

        True("preset descriptions differ",
            CleanPresets.Describe(CleanPreset.Quick)
                != CleanPresets.Describe(CleanPreset.Maximum));

        CleanResult result = new CleanResult(@"D:\clips\a.mp4");
        Equal("result output defaults to input path", @"D:\clips\a.mp4", result.OutputPath);
        result.Add("metadata", "EXIF/GPS", FindingAction.Removed, "cleared by ExifTool");
        result.Add("document", "2 hidden worksheets", FindingAction.Reported,
            "left in place; removing can break formula references");
        result.Add("bitstream", "HEVC hvcC SEI", FindingAction.Reported,
            "unreachable by stream copy; re-encode to clear");
        result.Add("document", "tracked changes", FindingAction.RemovedOptIn, "accepted all");
        Equal("counts removed findings", "1", result.CountOf(FindingAction.Removed).ToString());
        Equal("counts reported findings", "2", result.CountOf(FindingAction.Reported).ToString());
        Equal("counts opt-in findings", "1", result.CountOf(FindingAction.RemovedOptIn).ToString());
        Equal("findings retained in order", "4", result.Findings.Count.ToString());
    }

    private static void CopyModeTest()
    {
        string root = TestRoot();

        string file = Path.Combine(root, "holiday.mp4");
        File.WriteAllText(file, "payload");
        Equal(
            "copy path inserts cleaned before extension",
            Path.Combine(root, "holiday.cleaned.mp4"),
            Core.BuildCopyOutputPath(file));

        // An existing destination must never be silently overwritten.
        File.WriteAllText(Path.Combine(root, "holiday.cleaned.mp4"), "existing");
        Equal(
            "copy path avoids collision",
            Path.Combine(root, "holiday.cleaned-2.mp4"),
            Core.BuildCopyOutputPath(file));

        string noExt = Path.Combine(root, "readme");
        File.WriteAllText(noExt, "payload");
        Equal(
            "copy path handles missing extension",
            Path.Combine(root, "readme.cleaned"),
            Core.BuildCopyOutputPath(noExt));

        string tree = Path.Combine(root, "album");
        Directory.CreateDirectory(Path.Combine(tree, "nested"));
        File.WriteAllText(Path.Combine(tree, "a.txt"), "a");
        File.WriteAllText(Path.Combine(tree, "nested", "b.txt"), "b");
        File.WriteAllText(Path.Combine(tree, "skip.evanesco-tmp.mp4"), "tmp");

        Equal(
            "copy directory appends suffix",
            Path.Combine(root, "album-cleaned"),
            Core.BuildCopyOutputDirectory(tree));

        // A trailing separator must not produce an empty name.
        Equal(
            "copy directory tolerates trailing separator",
            Path.Combine(root, "album-cleaned"),
            Core.BuildCopyOutputDirectory(tree + Path.DirectorySeparatorChar));

        string destination = Core.BuildCopyOutputDirectory(tree);
        Core.CopyTree(tree, destination);
        True("tree copy brings files", File.Exists(Path.Combine(destination, "a.txt")));
        True(
            "tree copy preserves nesting",
            File.Exists(Path.Combine(destination, "nested", "b.txt")));
        True(
            "tree copy skips leftover temp files",
            !File.Exists(Path.Combine(destination, "skip.evanesco-tmp.mp4")));
        True("tree copy leaves source intact", File.Exists(Path.Combine(tree, "a.txt")));
    }

    private static string BuildDocx(string path, bool includeCustom)
    {
        using (FileStream stream = File.Create(path))
        using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            WriteEntry(zip, "[Content_Types].xml", "<Types />");
            WriteEntry(zip, "word/document.xml", "<document>the actual content</document>");
            WriteEntry(zip, OfficeCleaner.CorePart,
                "<?xml version=\"1.0\"?>"
                + "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\""
                + " xmlns:dc=\"http://purl.org/dc/elements/1.1/\">"
                + "<dc:creator>Jane Author</dc:creator>"
                + "<cp:lastModifiedBy>Bob Reviewer</cp:lastModifiedBy>"
                + "<cp:revision>17</cp:revision>"
                + "</cp:coreProperties>");
            WriteEntry(zip, OfficeCleaner.AppPart,
                "<?xml version=\"1.0\"?>"
                + "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\">"
                + "<Company>Contoso Ltd</Company><Manager>Alice Boss</Manager>"
                + "<TotalTime>842</TotalTime><Template>Secret.dotm</Template>"
                + "</Properties>");
            if (includeCustom)
            {
                WriteEntry(zip, OfficeCleaner.CustomPart,
                    "<?xml version=\"1.0\"?><Properties><custom>value</custom></Properties>");
            }
        }

        return path;
    }

    private static void OfficeCleanerTest()
    {
        True("docx recognised", OfficeCleaner.IsOoxmlFile(@"C:\docs\report.docx"));
        True("xlsm recognised", OfficeCleaner.IsOoxmlFile(@"C:\docs\book.XLSM"));
        True("odt recognised", OfficeCleaner.IsOdfFile(@"C:\docs\notes.odt"));
        True("odt is an office file", OfficeCleaner.IsOfficeFile(@"C:\docs\notes.odt"));
        True("mp4 is not an office file", !OfficeCleaner.IsOfficeFile(@"C:\clips\a.mp4"));
        True("jpg is not an office file", !OfficeCleaner.IsOfficeFile(@"C:\photos\a.jpg"));
        True("extensionless is not an office file", !OfficeCleaner.IsOfficeFile(@"C:\files\noext"));

        // Property parts are replaced; everything else is copied untouched.
        True("core part replaced", OfficeCleaner.ReplacementFor(OfficeCleaner.CorePart, false) != null);
        True("app part replaced", OfficeCleaner.ReplacementFor(OfficeCleaner.AppPart, false) != null);
        True("custom part replaced", OfficeCleaner.ReplacementFor(OfficeCleaner.CustomPart, false) != null);
        True("content is not replaced",
            OfficeCleaner.ReplacementFor("word/document.xml", false) == null);
        True("odf meta replaced", OfficeCleaner.ReplacementFor(OfficeCleaner.OdfMetaPart, true) != null);
        True("ooxml core not treated as odf part",
            OfficeCleaner.ReplacementFor(OfficeCleaner.CorePart, true) == null);

        List<string> described = OfficeCleaner.DescribeProperties(
            "<?xml version=\"1.0\"?><cp:coreProperties"
            + " xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\""
            + " xmlns:dc=\"http://purl.org/dc/elements/1.1/\">"
            + "<dc:creator>Jane Author</dc:creator>"
            + "<dc:title></dc:title>"
            + "<cp:revision>17</cp:revision></cp:coreProperties>");
        True("describes creator", described.Contains("creator=Jane Author"));
        True("describes revision", described.Contains("revision=17"));
        True("skips empty values", described.Count == 2);
        True("malformed xml is tolerated",
            OfficeCleaner.DescribeProperties("<not xml").Count == 0);

        string root = TestRoot();
        string docx = BuildDocx(Path.Combine(root, "report.docx"), true);
        long before = new FileInfo(docx).Length;

        CleanResult result = OfficeCleaner.Clean(docx, new CleanOptions());
        True("clean succeeded", result.Succeeded);
        True("clean reports what was found", result.Message.Contains("docProps/core.xml"));
        True("file still exists", File.Exists(docx));
        True("file is not empty", new FileInfo(docx).Length > 0);

        using (FileStream stream = File.OpenRead(docx))
        using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            ZipArchiveEntry core = zip.GetEntry(OfficeCleaner.CorePart);
            True("core part retained", core != null);
            string coreXml;
            using (StreamReader reader = new StreamReader(core.Open()))
                coreXml = reader.ReadToEnd();
            True("creator removed", !coreXml.Contains("Jane Author"));
            True("last modified by removed", !coreXml.Contains("Bob Reviewer"));
            True("revision removed", !coreXml.Contains("17"));

            ZipArchiveEntry app = zip.GetEntry(OfficeCleaner.AppPart);
            string appXml;
            using (StreamReader reader = new StreamReader(app.Open()))
                appXml = reader.ReadToEnd();
            True("company removed", !appXml.Contains("Contoso"));
            True("manager removed", !appXml.Contains("Alice Boss"));
            True("template removed", !appXml.Contains("Secret.dotm"));

            // The document body must survive untouched -- this cleans metadata,
            // not content.
            ZipArchiveEntry body = zip.GetEntry("word/document.xml");
            string bodyXml;
            using (StreamReader reader = new StreamReader(body.Open()))
                bodyXml = reader.ReadToEnd();
            Equal("document content preserved",
                "<document>the actual content</document>", bodyXml);

            True("content types preserved", zip.GetEntry("[Content_Types].xml") != null);

            // ZIP timestamps are naive local values, so the stored wall-clock
            // reading is what must be neutral -- and identical on any machine,
            // regardless of its timezone.
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                Equal(
                    "entry timestamp normalised: " + entry.FullName,
                    "2000-01-01 00:00",
                    entry.LastWriteTime.DateTime.ToString("yyyy-MM-dd HH:mm"));
            }
        }

        // A file that is not a real package must fail cleanly, not corrupt.
        string bogus = Path.Combine(root, "broken.docx");
        File.WriteAllText(bogus, "this is not a zip");
        CleanResult failure = OfficeCleaner.Clean(bogus, new CleanOptions());
        True("non-package reports failure", !failure.Succeeded);
        True("non-package left in place", File.Exists(bogus));
        Equal("non-package left unchanged", "this is not a zip", File.ReadAllText(bogus));
    }

    private static void VerifierTest()
    {
        string group, tag, value;
        True(
            "parses an exiftool line",
            Verifier.TryParseLine(
                "[EXIF]           Make                            : Canon",
                out group, out tag, out value));
        Equal("parsed group", "EXIF", group);
        Equal("parsed tag", "Make", tag);
        Equal("parsed value", "Canon", value);

        // GPS values contain colons; only the first after the tag delimits.
        Verifier.TryParseLine(
            "[Composite]      GPSPosition                     : 40 deg 42' 46.08\" N, 74 deg 0' 21.60\" W",
            out group, out tag, out value);
        Equal("parsed gps group", "Composite", group);
        True("parsed gps value keeps commas", value.Contains("74 deg"));

        True("rejects a non-tag line",
            !Verifier.TryParseLine("======== file.jpg", out group, out tag, out value));
        True("rejects empty input",
            !Verifier.TryParseLine("", out group, out tag, out value));

        True("zeroed date counts as cleared",
            Verifier.IsClearedValue("0000:00:00 00:00:00"));
        True("empty counts as cleared", Verifier.IsClearedValue(""));
        True("real value is not cleared", !Verifier.IsClearedValue("Canon"));

        // Leftover identity must be reported; structural readings must not.
        List<Finding> findings = Verifier.InterpretExifOutput(
            "[ExifTool]       ExifToolVersion                 : 13.59\r\n"
            + "[System]         FileName                        : a.jpg\r\n"
            + "[File]           MIMEType                        : image/jpeg\r\n"
            + "[EXIF]           Make                            : Canon\r\n"
            + "[GPS]            GPSLatitude                     : 40 deg\r\n"
            + "[QuickTime]      CreateDate                      : 0000:00:00 00:00:00\r\n"
            + "[Track1]         ImageWidth                      : 1920\r\n"
            + "[Composite]      Megapixels                      : 2.1\r\n");
        Equal("reports only surviving identity", "2", findings.Count.ToString());
        True("flags make", findings[0].Item == "EXIF:Make");
        True("flags gps", findings[1].Item == "GPS:GPSLatitude");
        True("leftovers are failures", findings[0].Action == FindingAction.Failed);

        Equal(
            "clean output yields nothing",
            "0",
            Verifier.InterpretExifOutput(
                "[ExifTool]       ExifToolVersion                 : 13.59\r\n"
                + "[System]         FileName                        : a.jpg\r\n").Count.ToString());

        // HEVC at Standard must warn; re-encoding must not.
        MediaInfo hevc = Encode.ParseMediaInfo(
            "codec_name=hevc\r\nwidth=1920\r\nheight=1080\r\nduration=5.0\r\n");
        List<Finding> standard = Verifier.KnownLimitations(
            hevc, new EncodeOptions { Tier = EncodeTier.Standard });
        bool warnedHevc = false;
        foreach (Finding finding in standard)
        {
            if (finding.Item.Contains("HEVC"))
                warnedHevc = true;
        }
        True("hevc gap surfaced at standard", warnedHevc);

        List<Finding> deep = Verifier.KnownLimitations(
            hevc, new EncodeOptions { Tier = EncodeTier.Deep });
        bool stillWarned = false;
        foreach (Finding finding in deep)
        {
            if (finding.Item.Contains("HEVC"))
                stillWarned = true;
        }
        True("hevc gap not claimed after re-encode", !stillWarned);

        MediaInfo h264 = Encode.ParseMediaInfo(
            "codec_name=h264\r\nwidth=1920\r\nheight=1080\r\nduration=5.0\r\n");
        bool h264Warned = false;
        foreach (Finding finding in Verifier.KnownLimitations(
            h264, new EncodeOptions { Tier = EncodeTier.Standard }))
        {
            if (finding.Item.Contains("HEVC"))
                h264Warned = true;
        }
        True("no hevc warning for h264", !h264Warned);

        MediaInfo audioOnly = Encode.ParseMediaInfo("duration=61.0\r\n");
        Equal(
            "no video limitations for audio",
            "0",
            Verifier.KnownLimitations(
                audioOnly, new EncodeOptions()).Count.ToString());

        Equal(
            "empty report is stated plainly",
            "Verification: nothing identifying found after cleaning.",
            Verifier.FormatReport(new List<Finding>()));

        string report = Verifier.FormatReport(findings);
        True("report headlines survivors", report.Contains("STILL PRESENT"));
        True("report names the tag", report.Contains("EXIF:Make"));
    }

    private static void WriteStream(string path, string streamName, string contents)
    {
        ToolRunner.RunAsync(
            Environment.GetEnvironmentVariable("ComSpec"),
            "/d /c echo " + contents + "> "
            + Core.QuoteWindowsArgument(path + ":" + streamName)).Wait();
    }

    private static void AlternateStreamTest()
    {
        // The unnamed default stream holds the file's contents and must never
        // be treated as removable.
        True("default stream is not a named stream",
            FileSystemScrub.ParseStreamName("::$DATA") == null);
        Equal("parses zone identifier", "Zone.Identifier",
            FileSystemScrub.ParseStreamName(":Zone.Identifier:$DATA"));
        Equal("parses arbitrary stream", "SyncState",
            FileSystemScrub.ParseStreamName(":SyncState:$DATA"));
        True("rejects malformed stream name",
            FileSystemScrub.ParseStreamName("nonsense") == null);
        True("rejects empty", FileSystemScrub.ParseStreamName("") == null);

        string root = TestRoot();
        string file = Path.Combine(root, "streams.txt");
        File.WriteAllText(file, "primary content");

        // .NET's File APIs reject paths containing a stream separator, so the
        // streams are created through cmd, which handles them natively.
        WriteStream(file, "Zone.Identifier", "ZoneId=3");
        WriteStream(file, "CustomTag", "tagged");

        List<string> streams = FileSystemScrub.ListAlternateStreams(file);
        True("finds zone identifier", streams.Contains("Zone.Identifier"));
        True("finds arbitrary stream", streams.Contains("CustomTag"));

        int removed = FileSystemScrub.RemoveAlternateStreams(file);
        True("removed both streams", removed >= 2);
        Equal("no streams remain", "0",
            FileSystemScrub.ListAlternateStreams(file).Count.ToString());

        // The file itself must survive having its streams stripped.
        True("file still exists", File.Exists(file));
        Equal("file contents intact", "primary content", File.ReadAllText(file));

        // Neutral names keep the extension and avoid collisions.
        string named = Path.Combine(root, "Q3_Budget_JSmith_FINAL.xlsx");
        File.WriteAllText(named, "book");
        int calls = 0;
        string neutral = FileSystemScrub.BuildNeutralName(
            named,
            delegate
            {
                calls++;
                return calls == 1 ? "taken" : "free";
            });
        Equal("neutral name keeps extension", ".xlsx", Path.GetExtension(neutral));
        True("neutral name drops the original", !neutral.Contains("JSmith"));

        File.WriteAllText(Path.Combine(root, "taken.xlsx"), "occupied");
        calls = 0;
        string second = FileSystemScrub.BuildNeutralName(
            named,
            delegate
            {
                calls++;
                return calls == 1 ? "taken" : "free";
            });
        Equal("neutral name skips a taken name",
            Path.Combine(root, "free.xlsx"), second);
    }

    private static void JpegNormalizeTest()
    {
        True("jpg recognised", Core.IsJpegFile(@"C:\photos\a.jpg"));
        True("jpeg recognised", Core.IsJpegFile(@"C:\photos\a.JPEG"));
        True("jfif recognised", Core.IsJpegFile("scan.jfif"));
        True("png is not jpeg", !Core.IsJpegFile(@"C:\photos\a.png"));
        True("mp4 is not jpeg", !Core.IsJpegFile(@"C:\clips\a.mp4"));
        True("extensionless is not jpeg", !Core.IsJpegFile(@"C:\files\noext"));

        string file = Path.GetFullPath(Path.Combine("tests", "Tests.cs"));
        string output = file + ".out";
        Equal(
            "jpeg normalize arguments",
            "-hide_banner -nostdin -loglevel error -y "
            + "-i " + Core.QuoteWindowsArgument(file) + " "
            + "-map_metadata -1 "
            + "-q:v 2 "
            + "-fflags +bitexact -flags:v +bitexact "
            + Core.QuoteWindowsArgument(output),
            Core.BuildJpegNormalizeArguments(file, output));

        string missing = Path.GetFullPath(
            Path.Combine("tests", "missing-" + Guid.NewGuid().ToString("N") + ".jpg"));
        Throws<ArgumentException>(
            "jpeg normalize rejects missing input",
            delegate { Core.BuildJpegNormalizeArguments(missing, missing + ".out"); });
    }

    private static void PdfRewriteTest()
    {
        True("pdf recognised", Core.IsPdfFile(@"C:\docs\report.pdf"));
        True("pdf recognised case-insensitively", Core.IsPdfFile("SCAN.PDF"));
        True("docx is not pdf", !Core.IsPdfFile(@"C:\docs\report.docx"));
        True("mp4 is not pdf", !Core.IsPdfFile(@"C:\clips\a.mp4"));
        True("extensionless is not pdf", !Core.IsPdfFile(@"C:\files\noext"));

        string file = Path.GetFullPath(Path.Combine("tests", "Tests.cs"));
        string output = file + ".out";
        // --empty starts a new document and --pages copies only the page tree,
        // which is what drops the information dictionary and catalog metadata.
        Equal(
            "qpdf arguments rebuild from pages",
            "--empty --pages " + Core.QuoteWindowsArgument(file)
            + " -- " + Core.QuoteWindowsArgument(output),
            Core.BuildQpdfArguments(file, output));

        string missing = Path.GetFullPath(
            Path.Combine("tests", "missing-" + Guid.NewGuid().ToString("N") + ".pdf"));
        Throws<ArgumentException>(
            "qpdf arguments reject missing input",
            delegate { Core.BuildQpdfArguments(missing, missing + ".out"); });
    }

    private const string WNs =
        "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string PNs =
        "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string SNs =
        "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RNs =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PkgRelNs =
        "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string CtNs =
        "http://schemas.openxmlformats.org/package/2006/content-types";

    private static string BuildPackage(string path, params string[] namesAndContents)
    {
        using (FileStream stream = File.Create(path))
        using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            for (int i = 0; i < namesAndContents.Length; i += 2)
                WriteEntry(zip, namesAndContents[i], namesAndContents[i + 1]);
        }

        return path;
    }

    private static string EntryText(string package, string entry)
    {
        using (FileStream stream = File.OpenRead(package))
        using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            ZipArchiveEntry found = zip.GetEntry(entry);
            if (found == null)
                return null;

            using (StreamReader reader = new StreamReader(found.Open()))
                return reader.ReadToEnd();
        }
    }

    private static bool HasEntry(string package, string entry)
    {
        return EntryText(package, entry) != null;
    }

    // Every sanitised package must still parse as XML everywhere, or the host
    // application will refuse to open it.
    private static bool AllPartsParse(string package)
    {
        using (FileStream stream = File.OpenRead(package))
        using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (!entry.FullName.EndsWith(".xml", StringComparison.Ordinal)
                    && !entry.FullName.EndsWith(".rels", StringComparison.Ordinal))
                {
                    continue;
                }

                try
                {
                    using (StreamReader reader = new StreamReader(entry.Open()))
                        System.Xml.Linq.XDocument.Parse(reader.ReadToEnd());
                }
                catch (System.Xml.XmlException)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void CommentRemovalTest()
    {
        string root = TestRoot();
        string docx = BuildPackage(
            Path.Combine(root, "comments.docx"),
            "[Content_Types].xml",
            "<Types xmlns=\"" + CtNs + "\">"
            + "<Override PartName=\"/word/document.xml\" ContentType=\"a\" />"
            + "<Override PartName=\"/word/comments.xml\" ContentType=\"b\" />"
            + "</Types>",
            "word/document.xml",
            "<w:document xmlns:w=\"" + WNs + "\"><w:body><w:p>"
            + "<w:commentRangeStart w:id=\"1\" />"
            + "<w:r><w:t>real body text</w:t></w:r>"
            + "<w:commentRangeEnd w:id=\"1\" />"
            + "<w:r><w:commentReference w:id=\"1\" /></w:r>"
            + "</w:p></w:body></w:document>",
            "word/comments.xml",
            "<w:comments xmlns:w=\"" + WNs + "\"><w:comment w:id=\"1\" w:author=\"Bob Reviewer\">"
            + "<w:p><w:r><w:t>this is a private remark</w:t></w:r></w:p>"
            + "</w:comment></w:comments>",
            "word/_rels/document.xml.rels",
            "<Relationships xmlns=\"" + PkgRelNs + "\">"
            + "<Relationship Id=\"rId1\" Type=\"x\" Target=\"comments.xml\" />"
            + "</Relationships>");

        CleanOptions options = new CleanOptions();
        options.Documents.RemoveComments = true;
        CleanResult result = OfficeCleaner.Clean(docx, options);

        True("comment clean succeeded", result.Succeeded);
        True("comments part deleted", !HasEntry(docx, "word/comments.xml"));

        string body = EntryText(docx, "word/document.xml");
        True("comment text gone", !body.Contains("private remark"));
        True("comment author gone", !body.Contains("Bob Reviewer"));
        True("range start anchor removed", !body.Contains("commentRangeStart"));
        True("range end anchor removed", !body.Contains("commentRangeEnd"));
        True("reference removed", !body.Contains("commentReference"));
        // The point of the exercise: the document itself must survive.
        True("body text preserved", body.Contains("real body text"));

        string rels = EntryText(docx, "word/_rels/document.xml.rels");
        True("relationship to comments removed", !rels.Contains("comments.xml"));

        string types = EntryText(docx, "[Content_Types].xml");
        True("content type override removed", !types.Contains("/word/comments.xml"));
        True("document override retained", types.Contains("/word/document.xml"));

        True("package still parses", AllPartsParse(docx));
    }

    private static void SpeakerNotesTest()
    {
        string root = TestRoot();
        string pptx = BuildPackage(
            Path.Combine(root, "deck.pptx"),
            "[Content_Types].xml",
            "<Types xmlns=\"" + CtNs + "\">"
            + "<Override PartName=\"/ppt/slides/slide1.xml\" ContentType=\"a\" />"
            + "<Override PartName=\"/ppt/notesSlides/notesSlide1.xml\" ContentType=\"b\" />"
            + "</Types>",
            "ppt/slides/slide1.xml",
            "<p:sld xmlns:p=\"" + PNs + "\"><p:cSld>visible slide content</p:cSld></p:sld>",
            "ppt/slides/_rels/slide1.xml.rels",
            "<Relationships xmlns=\"" + PkgRelNs + "\">"
            + "<Relationship Id=\"rId1\" Type=\"x\" Target=\"../notesSlides/notesSlide1.xml\" />"
            + "</Relationships>",
            "ppt/notesSlides/notesSlide1.xml",
            "<p:notes xmlns:p=\"" + PNs + "\">remember to mention the lawsuit</p:notes>");

        CleanOptions options = new CleanOptions();
        options.Documents.RemoveSpeakerNotes = true;
        CleanResult result = OfficeCleaner.Clean(pptx, options);

        True("notes clean succeeded", result.Succeeded);
        True("notes part deleted", !HasEntry(pptx, "ppt/notesSlides/notesSlide1.xml"));
        True("slide retained", HasEntry(pptx, "ppt/slides/slide1.xml"));
        True("slide content preserved",
            EntryText(pptx, "ppt/slides/slide1.xml").Contains("visible slide content"));

        string rels = EntryText(pptx, "ppt/slides/_rels/slide1.xml.rels");
        True("relative relationship resolved and removed", !rels.Contains("notesSlide1"));

        string types = EntryText(pptx, "[Content_Types].xml");
        True("notes override removed", !types.Contains("notesSlide1.xml"));
        True("slide override retained", types.Contains("/ppt/slides/slide1.xml"));

        True("package still parses", AllPartsParse(pptx));
    }

    private static void TrackedChangesTest()
    {
        string root = TestRoot();
        string docx = BuildPackage(
            Path.Combine(root, "tracked.docx"),
            "[Content_Types].xml", "<Types xmlns=\"" + CtNs + "\" />",
            "word/document.xml",
            "<w:document xmlns:w=\"" + WNs + "\"><w:body><w:p w:rsidR=\"00AB12\">"
            + "<w:r><w:t>kept text </w:t></w:r>"
            + "<w:ins w:id=\"1\" w:author=\"Jane\"><w:r><w:t>inserted text</w:t></w:r></w:ins>"
            + "<w:del w:id=\"2\" w:author=\"Jane\"><w:r><w:delText>deleted secret</w:delText></w:r></w:del>"
            + "<w:rPr><w:rPrChange w:id=\"3\" w:author=\"Jane\"><w:rPr /></w:rPrChange></w:rPr>"
            + "</w:p></w:body></w:document>",
            "word/settings.xml",
            "<w:settings xmlns:w=\"" + WNs + "\"><w:rsids><w:rsid w:val=\"00AB12\" /></w:rsids></w:settings>");

        CleanOptions options = new CleanOptions();
        options.Documents.AcceptTrackedChanges = true;
        CleanResult result = OfficeCleaner.Clean(docx, options);

        True("tracked change clean succeeded", result.Succeeded);
        string body = EntryText(docx, "word/document.xml");

        // Accepting means insertions become normal text and deletions vanish.
        True("original text kept", body.Contains("kept text"));
        True("inserted text kept", body.Contains("inserted text"));
        True("insertion wrapper unwrapped", !body.Contains("w:ins "));
        True("deleted text discarded", !body.Contains("deleted secret"));
        True("deletion wrapper gone", !body.Contains("w:del "));
        True("author name gone", !body.Contains("Jane"));
        True("property change record gone", !body.Contains("rPrChange"));
        True("revision id attribute gone", !body.Contains("00AB12"));

        string settings = EntryText(docx, "word/settings.xml");
        True("rsid table gone from settings", !settings.Contains("00AB12"));

        True("package still parses", AllPartsParse(docx));
    }

    private static void HiddenSheetTest()
    {
        string root = TestRoot();
        string workbookXml =
            "<workbook xmlns=\"" + SNs + "\" xmlns:r=\"" + RNs + "\"><sheets>"
            + "<sheet name=\"Visible\" sheetId=\"1\" r:id=\"rId1\" />"
            + "<sheet name=\"SecretRates\" sheetId=\"2\" state=\"hidden\" r:id=\"rId2\" />"
            + "</sheets></workbook>";
        string relsXml =
            "<Relationships xmlns=\"" + PkgRelNs + "\">"
            + "<Relationship Id=\"rId1\" Type=\"x\" Target=\"worksheets/sheet1.xml\" />"
            + "<Relationship Id=\"rId2\" Type=\"x\" Target=\"worksheets/sheet2.xml\" />"
            + "</Relationships>";

        // Default: found, reported, and left strictly alone.
        string reportOnly = BuildPackage(
            Path.Combine(root, "report.xlsx"),
            "[Content_Types].xml", "<Types xmlns=\"" + CtNs + "\" />",
            "xl/workbook.xml", workbookXml,
            "xl/_rels/workbook.xml.rels", relsXml,
            "xl/worksheets/sheet1.xml", "<worksheet xmlns=\"" + SNs + "\">visible</worksheet>",
            "xl/worksheets/sheet2.xml", "<worksheet xmlns=\"" + SNs + "\">hidden rates</worksheet>");

        CleanResult reported = OfficeCleaner.Clean(reportOnly, new CleanOptions());
        True("hidden sheet clean succeeded", reported.Succeeded);
        True("hidden sheet left in place", HasEntry(reportOnly, "xl/worksheets/sheet2.xml"));

        bool flagged = false;
        foreach (Finding finding in reported.Findings)
        {
            if (finding.Item.Contains("hidden worksheet")
                && finding.Action == FindingAction.Reported
                && finding.Detail.Contains("SecretRates"))
            {
                flagged = true;
            }
        }

        True("hidden sheet reported by name", flagged);

        // Opt-in: actually removed.
        string removeIt = BuildPackage(
            Path.Combine(root, "remove.xlsx"),
            "[Content_Types].xml", "<Types xmlns=\"" + CtNs + "\" />",
            "xl/workbook.xml", workbookXml,
            "xl/_rels/workbook.xml.rels", relsXml,
            "xl/worksheets/sheet1.xml", "<worksheet xmlns=\"" + SNs + "\">visible</worksheet>",
            "xl/worksheets/sheet2.xml", "<worksheet xmlns=\"" + SNs + "\">hidden rates</worksheet>");

        CleanOptions options = new CleanOptions();
        options.Documents.RemoveHiddenSheets = true;
        CleanResult removed = OfficeCleaner.Clean(removeIt, options);

        True("removal succeeded", removed.Succeeded);
        True("hidden sheet part deleted", !HasEntry(removeIt, "xl/worksheets/sheet2.xml"));
        True("visible sheet retained", HasEntry(removeIt, "xl/worksheets/sheet1.xml"));

        string workbook = EntryText(removeIt, "xl/workbook.xml");
        True("hidden sheet entry removed", !workbook.Contains("SecretRates"));
        True("visible sheet entry retained", workbook.Contains("Visible"));

        string rels = EntryText(removeIt, "xl/_rels/workbook.xml.rels");
        True("hidden sheet relationship removed", !rels.Contains("sheet2.xml"));
        True("visible sheet relationship retained", rels.Contains("sheet1.xml"));

        True("package still parses", AllPartsParse(removeIt));
    }

    private static void SanitizerLeavesUnaskedContentAloneTest()
    {
        // Nothing opted into: comments, notes and tracked changes must all
        // survive untouched. Sanitisation is never implicit.
        string root = TestRoot();
        string docx = BuildPackage(
            Path.Combine(root, "untouched.docx"),
            "[Content_Types].xml", "<Types xmlns=\"" + CtNs + "\" />",
            "word/document.xml",
            "<w:document xmlns:w=\"" + WNs + "\"><w:body><w:p>"
            + "<w:commentRangeStart w:id=\"1\" />"
            + "<w:ins w:id=\"2\" w:author=\"Jane\"><w:r><w:t>inserted</w:t></w:r></w:ins>"
            + "</w:p></w:body></w:document>",
            "word/comments.xml",
            "<w:comments xmlns:w=\"" + WNs + "\"><w:comment w:author=\"Bob\" /></w:comments>");

        CleanResult result = OfficeCleaner.Clean(docx, new CleanOptions());
        True("default clean succeeded", result.Succeeded);
        True("comments part retained by default", HasEntry(docx, "word/comments.xml"));

        string body = EntryText(docx, "word/document.xml");
        True("anchors retained by default", body.Contains("commentRangeStart"));
        True("tracked changes retained by default", body.Contains("w:ins"));
        True("package still parses", AllPartsParse(docx));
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
        CodecProbeTest();
        EncodeTest();
        CleanModelTest();
        CopyModeTest();
        OfficeCleanerTest();
        VerifierTest();
        AlternateStreamTest();
        JpegNormalizeTest();
        PdfRewriteTest();
        CommentRemovalTest();
        SpeakerNotesTest();
        TrackedChangesTest();
        HiddenSheetTest();
        SanitizerLeavesUnaskedContentAloneTest();
        FileSystemScrubTest();
        RuntimeExtractionTest();
        ZipSlipTest();
        MissingFFmpegTest();
        DefaultRuntimeRootTest();
        StaleRuntimeTest();
        RetiredRuntimePurgeTest();
        RunnerDualStreamTest();

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
