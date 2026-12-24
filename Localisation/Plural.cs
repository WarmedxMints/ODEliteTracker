namespace ODEliteTracker.Localisation
{
    internal enum PluralForm
    {
        One,
        Few,
        Many
    }

    /// <summary>Which form of a word goes with a number.</summary>
    internal static class Plural
    {
        public static PluralForm GetForm(string code, long count)
        {
            var last = count % 10;
            var isTeen = count % 100 is > 10 and < 20;

            return code.Split('-', '_')[0].ToLowerInvariant() switch
            {
                "ru" or "uk" or "be" or "sr" or "hr" or "bs" => isTeen ? PluralForm.Many
                                                              : last == 1 ? PluralForm.One
                                                              : last is >= 2 and <= 4 ? PluralForm.Few
                                                              : PluralForm.Many,
                "pl" => count == 1 ? PluralForm.One
                      : !isTeen && last is >= 2 and <= 4 ? PluralForm.Few
                      : PluralForm.Many,
                "cs" or "sk" => count == 1 ? PluralForm.One
                              : count is >= 2 and <= 4 ? PluralForm.Few
                              : PluralForm.Many,
                // Nothing at all is singular in these
                "fr" => count <= 1 ? PluralForm.One : PluralForm.Many,
                "pt" when !code.EndsWith("PT", StringComparison.OrdinalIgnoreCase) => count <= 1 ? PluralForm.One : PluralForm.Many,
                // These don't change the word
                "ja" or "ko" or "zh" or "th" or "vi" or "id" => PluralForm.Many,
                _ => count == 1 ? PluralForm.One : PluralForm.Many
            };
        }
    }
}
