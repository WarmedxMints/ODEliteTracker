using System.Buffers.Text;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>A link from a website that opens a build here, "odet://import?data=" then SLEF packed with zlib and base 64 for links.</summary>
    public static class BuildLink
    {
        public const string Scheme = "odet";
        private const string Data = "data=";

        /// <summary>Whether to offer to open links. Only for testing until a website has a button for them, then make it true for every build.</summary>
        public static bool IsOffered =>
#if DEBUG
            true;
#else
            false;
#endif

        public static bool IsLink(string? text) => text?.TrimStart().StartsWith($"{Scheme}:", StringComparison.OrdinalIgnoreCase) == true;

        /// <param name="error">What to tell the user, or null if it was read.</param>
        /// <returns>Null if it can't be read.</returns>
        public static string? Unpack(string link, out string? error)
        {
            error = null;
            link = link.Trim();

            //Windows and browsers may add a slash before the question mark
            var query = link.IndexOf('?');
            var action = query < 0 ? string.Empty : link[(Scheme.Length + 1)..query].Trim('/');

            if (!action.Equals("import", StringComparison.OrdinalIgnoreCase)
                || link[(query + 1)..].Split('&').FirstOrDefault(x => x.StartsWith(Data, StringComparison.OrdinalIgnoreCase)) is not { } data)
            {
                error = "That link is for something this version of Elite Tracker can't do. Check for an update, then try again.";
                return null;
            }

            try
            {
                var packed = Base64Url.DecodeFromChars(Uri.UnescapeDataString(data[Data.Length..]));
                using var zlib = new ZLibStream(new MemoryStream(packed), CompressionMode.Decompress);

                if (ShareCode.Read(zlib) is { } text)
                    return new UTF8Encoding(false, true).GetString(text);
            }
            catch (Exception e) when (e is FormatException or InvalidDataException or ArgumentException)
            {
                //Reported below
            }

            error = "Part of that link is missing or has changed. Try it again from the website, or copy the build's SLEF export and choose Import Build.";
            return null;
        }
    }
}
