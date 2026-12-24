using System.Text;

namespace ODEliteTracker.Localisation
{
    /// <summary>
    /// English made longer, to find what doesn't fit before anyone translates it. Most languages need up to 40% more room.
    /// Text without any accents hasn't been made translatable yet.
    /// </summary>
    public static class TestLanguage
    {
        public const string Code = "test";
        private const double ExtraLength = 0.4;
        private const string Vowels = "aeiouAEIOU";
        private const string Accented = "àéîöüÀÉÎÖÜ";

        public static Language Language { get; } = new()
        {
            Code = Code,
            Name = "Test (long text)",
            // Only for its letters, as the rest is made up as it is needed
            Texts = new() { [Vowels] = Accented },
        };

        public static string Lengthen(string english)
        {
            var wanted = (int)Math.Ceiling(english.Count(char.IsLetter) * ExtraLength);
            var vowels = english.Count(x => Vowels.Contains(x));
            var result = new StringBuilder(english.Length + wanted);
            var isValue = false;
            var added = 0;
            var seen = 0;

            foreach (var letter in english)
            {
                // The values a text is given, such as {0:N0}, have to stay as they are
                isValue = letter == '{' || (isValue && letter != '}');
                result.Append(letter);

                if (isValue || Vowels.IndexOf(letter) is not (>= 0 and var index))
                    continue;

                seen++;
                while (added < wanted * seen / vowels)
                {
                    result.Append(char.ToLower(Accented[index]));
                    added++;
                }
            }
            return result.ToString();
        }
    }
}
