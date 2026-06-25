using System;
using System.IO;
using System.Text;

namespace Evanesco
{
    public static class Core
    {
        public static string QuoteWindowsArgument(string value)
        {
            if (value == null)
                throw new ArgumentNullException("value");

            StringBuilder result = new StringBuilder("\"");
            int backslashes = 0;

            foreach (char character in value)
            {
                if (character == '\\')
                {
                    backslashes++;
                }
                else
                {
                    if (character == '"')
                        result.Append('\\', backslashes * 2 + 1);
                    else
                        result.Append('\\', backslashes);

                    result.Append(character);
                    backslashes = 0;
                }
            }

            result.Append('\\', backslashes * 2);
            return result.Append('"').ToString();
        }

        public static string BuildExifToolArguments(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path))
                throw new ArgumentException("Path does not exist.", "path");

            return "-api LargeFileSupport=1 "
                + "-all= "
                + "-QuickTime:CreateDate= -QuickTime:ModifyDate= "
                + "-TrackCreateDate= -TrackModifyDate= "
                + "-MediaCreateDate= -MediaModifyDate= "
                + "-overwrite_original "
                + (Directory.Exists(path) ? "-r " : "")
                + QuoteWindowsArgument(path);
        }
    }
}
