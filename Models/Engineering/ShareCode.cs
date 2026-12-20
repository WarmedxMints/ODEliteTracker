using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>Packs text into a code that can be pasted into a chat, such as "ODET1-abc123;".</summary>
    public static class ShareCode
    {
        private const string Name = "ODET";
        private const int Version = 1;
        private const char End = ';';
        private const int CheckLength = 4;
        //Far more than any ship needs. Codes come from other people, and a short one could unpack to gigabytes
        private const int MaxLength = 1024 * 1024;

        public static string Pack(string text)
        {
            var data = Encoding.UTF8.GetBytes(text);
            using var packed = new MemoryStream();
            packed.Write(GetCheck(data));

            using (var brotli = new BrotliStream(packed, CompressionLevel.SmallestSize, true))
                brotli.Write(data);

            //Not the version of base 64 for links, as chats use its underscores for italics
            return $"{Name}{Version}-{Convert.ToBase64String(packed.ToArray()).TrimEnd('=')}{End}";
        }

        /// <summary>Finds a code, which can have other text around it.</summary>
        /// <param name="error">What to tell the user, or null if there is no code or it was read.</param>
        /// <returns>Null if there isn't one that can be read.</returns>
        public static string? Unpack(string text, out string? error)
        {
            error = null;

            if (Find(text) is not var (version, start))
                return null;

            if (version != Version)
            {
                error = "That share code is from a newer version of Elite Tracker. Update it, then try again.";
                return null;
            }

            error = "Part of that share code is missing or has changed. Copy all of it, from ODET to the semicolon, then try again.";
            var end = text.IndexOf(End, start);

            if (end < 0)
                return null;

            //Emails and some chats split long lines
            var code = string.Concat(text[start..end].Where(x => !char.IsWhiteSpace(x)));

            try
            {
                var packed = Convert.FromBase64String(code.PadRight((code.Length + 3) / 4 * 4, '='));

                if (packed.Length <= CheckLength || Unpack(packed) is not { } data || !GetCheck(data).SequenceEqual(packed.Take(CheckLength)))
                    return null;

                error = null;
                return Encoding.UTF8.GetString(data);
            }
            catch (Exception e) when (e is FormatException or InvalidDataException or InvalidOperationException)
            {
                return null;
            }
        }

        /// <summary>The version of the first code, and where its contents start.</summary>
        private static (int Version, int Start)? Find(string text)
        {
            for (var i = text.IndexOf(Name, StringComparison.Ordinal); i >= 0; i = text.IndexOf(Name, i + 1, StringComparison.Ordinal))
            {
                var dash = i + Name.Length;

                while (dash < text.Length && char.IsAsciiDigit(text[dash]))
                    dash++;

                if (dash < text.Length && text[dash] == '-' && int.TryParse(text[(i + Name.Length)..dash], out var version))
                    return (version, dash + 1);
            }

            return null;
        }

        private static byte[]? Unpack(byte[] packed)
        {
            using var brotli = new BrotliStream(new MemoryStream(packed, CheckLength, packed.Length - CheckLength), CompressionMode.Decompress);
            return Read(brotli);
        }

        /// <returns>Null if there is far too much to be a ship.</returns>
        internal static byte[]? Read(Stream unpacked)
        {
            using var data = new MemoryStream();
            var buffer = new byte[8192];

            for (var count = unpacked.Read(buffer); count > 0; count = unpacked.Read(buffer))
            {
                data.Write(buffer, 0, count);

                if (data.Length > MaxLength)
                    return null;
            }

            return data.ToArray();
        }

        private static byte[] GetCheck(byte[] data) => SHA256.HashData(data)[..CheckLength];
    }
}
