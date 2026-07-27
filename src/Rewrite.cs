using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Evanesco
{
    public enum RewriteMode
    {
        Generic,
        Custom,
        Randomize
    }

    // A resolved set of replacement metadata values. Any field left null is
    // not written, so it stays cleared by the -all= / -map_metadata -1 pass.
    public sealed class RewriteProfile
    {
        public string Make;
        public string Model;
        public string Software;
        public string DateTimeExif;   // "YYYY:MM:DD HH:MM:SS"
        public double? GpsLat;
        public double? GpsLon;
        public string Artist;
        public string Copyright;
    }

    public static class Rewrite
    {
        private static readonly string[] RandomCameras = new string[]
        {
            "Apple|iPhone 13|17.1",
            "Apple|iPhone 14 Pro|17.4",
            "Apple|iPhone 12|16.6",
            "samsung|SM-G991B|13",
            "Google|Pixel 6|14",
            "Google|Pixel 7|14",
            "Canon|Canon EOS R6|1.5.2",
            "SONY|ILCE-7M3|4.01",
            "NIKON CORPORATION|NIKON Z 6|1.40",
            "FUJIFILM|X-T4|1.41"
        };

        // Populated-area anchors so randomized coordinates stay plausible
        // instead of landing in open ocean.
        private static readonly string[] RandomCities = new string[]
        {
            "40.7128|-74.0060",   // New York
            "51.5074|-0.1278",    // London
            "35.6762|139.6503",   // Tokyo
            "-33.8688|151.2093",  // Sydney
            "48.8566|2.3522",     // Paris
            "37.7749|-122.4194",  // San Francisco
            "1.3521|103.8198",    // Singapore
            "-23.5505|-46.6333"   // Sao Paulo
        };

        private static readonly string[] RandomArtists = new string[]
        {
            "Alex Morgan", "Jordan Lee", "Sam Rivera", "Casey Kim",
            "Taylor Brooks", "Jamie Chen"
        };

        public static RewriteProfile Generic()
        {
            return new RewriteProfile
            {
                Make = "Apple",
                Model = "iPhone 13",
                Software = "17.0",
                DateTimeExif = "2020:01:01 12:00:00",
                GpsLat = null,
                GpsLon = null,
                Artist = null,
                Copyright = null
            };
        }

        public static RewriteProfile Randomize(Random rng)
        {
            if (rng == null)
                throw new ArgumentNullException("rng");

            string[] camera = RandomCameras[rng.Next(RandomCameras.Length)].Split('|');
            string[] city = RandomCities[rng.Next(RandomCities.Length)].Split('|');
            double baseLat = double.Parse(city[0], CultureInfo.InvariantCulture);
            double baseLon = double.Parse(city[1], CultureInfo.InvariantCulture);

            int year = 2018 + rng.Next(6);
            int month = 1 + rng.Next(12);
            int day = 1 + rng.Next(28);
            int hour = rng.Next(24);
            int minute = rng.Next(60);
            int second = rng.Next(60);

            return new RewriteProfile
            {
                Make = camera[0],
                Model = camera[1],
                Software = camera[2],
                DateTimeExif = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:D4}:{1:D2}:{2:D2} {3:D2}:{4:D2}:{5:D2}",
                    year, month, day, hour, minute, second),
                GpsLat = Math.Round(baseLat + (rng.NextDouble() - 0.5) * 0.04, 4),
                GpsLon = Math.Round(baseLon + (rng.NextDouble() - 0.5) * 0.04, 4),
                Artist = RandomArtists[rng.Next(RandomArtists.Length)],
                Copyright = null
            };
        }

        public static string ToIsoDate(string exif)
        {
            if (string.IsNullOrWhiteSpace(exif) || exif.Length < 19 || exif[10] != ' ')
                return exif;

            return exif.Substring(0, 10).Replace(':', '-') + "T" + exif.Substring(11, 8);
        }

        public static string LocationIso6709(double lat, double lon)
        {
            return lat.ToString("+0.0000;-0.0000", CultureInfo.InvariantCulture)
                + lon.ToString("+0.0000;-0.0000", CultureInfo.InvariantCulture)
                + "/";
        }

        private static string Abs(double value)
        {
            return Math.Abs(value).ToString("0.######", CultureInfo.InvariantCulture);
        }

        private static void AppendTag(StringBuilder builder, string tag, string value)
        {
            builder.Append(Core.QuoteWindowsArgument(tag + value)).Append(' ');
        }

        private static void AppendMetadata(StringBuilder builder, string keyValue)
        {
            builder.Append("-metadata ")
                .Append(Core.QuoteWindowsArgument(keyValue))
                .Append(' ');
        }

        // Shared by the remux rewrite and the re-encode tiers so both stamp an
        // identical identity. Fields left null stay cleared by -map_metadata -1.
        public static void AppendProfileMetadata(StringBuilder builder, RewriteProfile profile)
        {
            if (builder == null)
                throw new ArgumentNullException("builder");
            if (profile == null)
                throw new ArgumentNullException("profile");

            if (!string.IsNullOrEmpty(profile.Make))
                AppendMetadata(builder, "make=" + profile.Make);
            if (!string.IsNullOrEmpty(profile.Model))
                AppendMetadata(builder, "model=" + profile.Model);
            if (!string.IsNullOrEmpty(profile.Software))
                AppendMetadata(builder, "software=" + profile.Software);
            if (!string.IsNullOrEmpty(profile.DateTimeExif))
                AppendMetadata(builder, "creation_time=" + ToIsoDate(profile.DateTimeExif) + "Z");
            if (!string.IsNullOrEmpty(profile.Artist))
                AppendMetadata(builder, "artist=" + profile.Artist);
            if (!string.IsNullOrEmpty(profile.Copyright))
                AppendMetadata(builder, "copyright=" + profile.Copyright);
            if (profile.GpsLat.HasValue && profile.GpsLon.HasValue)
                AppendMetadata(builder, "location="
                    + LocationIso6709(profile.GpsLat.Value, profile.GpsLon.Value));
        }

        public static string BuildExifToolArguments(string path, RewriteProfile profile)
        {
            if (!File.Exists(path) && !Directory.Exists(path))
                throw new ArgumentException("Path does not exist.", "path");
            if (profile == null)
                throw new ArgumentNullException("profile");

            StringBuilder builder = new StringBuilder();
            builder.Append("-api LargeFileSupport=1 -all= ");
            builder.Append("-QuickTime:CreateDate= -QuickTime:ModifyDate= ");
            builder.Append("-TrackCreateDate= -TrackModifyDate= ");
            builder.Append("-MediaCreateDate= -MediaModifyDate= ");

            if (!string.IsNullOrEmpty(profile.Make))
                AppendTag(builder, "-Make=", profile.Make);
            if (!string.IsNullOrEmpty(profile.Model))
                AppendTag(builder, "-Model=", profile.Model);
            if (!string.IsNullOrEmpty(profile.Software))
                AppendTag(builder, "-Software=", profile.Software);
            if (!string.IsNullOrEmpty(profile.DateTimeExif))
            {
                AppendTag(builder, "-DateTimeOriginal=", profile.DateTimeExif);
                AppendTag(builder, "-CreateDate=", profile.DateTimeExif);
                AppendTag(builder, "-ModifyDate=", profile.DateTimeExif);
            }
            if (profile.GpsLat.HasValue && profile.GpsLon.HasValue)
            {
                AppendTag(builder, "-GPSLatitude=", Abs(profile.GpsLat.Value));
                AppendTag(builder, "-GPSLatitudeRef=", profile.GpsLat.Value >= 0 ? "N" : "S");
                AppendTag(builder, "-GPSLongitude=", Abs(profile.GpsLon.Value));
                AppendTag(builder, "-GPSLongitudeRef=", profile.GpsLon.Value >= 0 ? "E" : "W");
            }
            if (!string.IsNullOrEmpty(profile.Artist))
            {
                AppendTag(builder, "-Artist=", profile.Artist);
                AppendTag(builder, "-XMP:Creator=", profile.Artist);
            }
            if (!string.IsNullOrEmpty(profile.Copyright))
            {
                AppendTag(builder, "-Copyright=", profile.Copyright);
                AppendTag(builder, "-XMP:Rights=", profile.Copyright);
            }

            builder.Append("-overwrite_original ");
            if (Directory.Exists(path))
                builder.Append(Core.BuildExifToolDirectoryExcludes()).Append("-r ");
            builder.Append(Core.QuoteWindowsArgument(path));
            return builder.ToString();
        }

        public static string BuildFFmpegArguments(
            string inputPath,
            string outputPath,
            RewriteProfile profile,
            string videoCodec)
        {
            if (!File.Exists(inputPath))
                throw new ArgumentException("Input file does not exist.", "inputPath");
            if (string.IsNullOrWhiteSpace(outputPath))
                throw new ArgumentException("Output path is required.", "outputPath");
            if (profile == null)
                throw new ArgumentNullException("profile");

            StringBuilder builder = new StringBuilder();
            builder.Append("-hide_banner -nostdin -loglevel error -y ");
            builder.Append("-i ").Append(Core.QuoteWindowsArgument(inputPath)).Append(' ');
            builder.Append("-map 0:V? -map 0:a? -map 0:s? ");
            builder.Append("-map_metadata -1 -map_chapters -1 ");

            AppendProfileMetadata(builder, profile);

            // use_metadata_tags routes make/model/software into the QuickTime
            // "keys" atom. Without it the MP4 muxer silently drops all three --
            // the same atom real iPhones use for com.apple.quicktime.make.
            //
            // bitexact stops ffmpeg stamping its own "Lavf<version>" encoder tag,
            // which would otherwise leak straight back in as new metadata.
            builder.Append("-c copy ");
            builder.Append(Core.BuildSeiFilterArgument(videoCodec));
            builder.Append("-movflags use_metadata_tags ");
            builder.Append("-fflags +bitexact -flags:v +bitexact -flags:a +bitexact ");
            builder.Append(Core.QuoteWindowsArgument(outputPath));
            return builder.ToString();
        }
    }
}
