using System.Buffers;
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
        private static readonly SearchValues<char> DataCharacters = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_");

        /// <summary>Shows a build to anyone, with a button that opens it here. The same data goes after the #, which browsers don't send to the site.</summary>
        public const string PageUrl = "https://odelitetracker.github.io/build/";

        public static bool IsLink(string? text) => text?.TrimStart().StartsWith($"{Scheme}:", StringComparison.OrdinalIgnoreCase) == true;

        /// <summary>A link to the web page.</summary>
        public static string GetPageLink(string text)
        {
            using var packed = new MemoryStream();

            using (var zlib = new ZLibStream(packed, CompressionLevel.SmallestSize, true))
                zlib.Write(Encoding.UTF8.GetBytes(text));

            return $"{PageUrl}#{Base64Url.EncodeToString(packed.ToArray())}";
        }

        /// <summary>Turns a link to the web page, which can have other text around it, into one that opens here.</summary>
        /// <returns>Null if there isn't one.</returns>
        public static string? FromPage(string? text)
        {
            var start = text?.IndexOf($"{PageUrl}#", StringComparison.OrdinalIgnoreCase) ?? -1;

            if (start < 0)
                return null;

            var data = text![(start + PageUrl.Length + 1)..];
            var end = data.AsSpan().IndexOfAnyExcept(DataCharacters);
            return $"{Scheme}://import?{Data}{(end < 0 ? data : data[..end])}";
        }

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

            error = "Part of that link is missing or has changed. Try it again from the website, or copy a share code or the build's SLEF export and choose Import Build.";
            return null;
        }
    }
}
