using ODEliteTracker.Localisation;
using ODMVVM.Helpers;
using ODMVVM.ViewModels;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Windows.Data;

namespace ODEliteTracker.Localisation
{
    /// <summary>One text on screen, which changes with the language.</summary>
    public sealed class LocalisedText(string english) : ODObservableObject
    {
        public string Value => Loc.Get(english);

        /// <summary>For controls made by code. Views use {loc:Text}.</summary>
        public Binding CreateBinding() => new(nameof(Value)) { Source = this, Mode = BindingMode.OneWay };

        internal void Update() => OnPropertyChanged(nameof(Value));
    }

    /// <summary>
    /// Gives text in the user's language. Views use {loc:Text 'The English'}, and code uses Get or Format.
    /// Only for what is shown: text that is compared, saved or sent has to stay in English.
    /// </summary>
    public static class Loc
    {
        private const string ResourcePrefix = "Languages.";

        private static readonly ConcurrentDictionary<string, LocalisedText> texts = new();
        private static volatile Language current = Language.English;

        /// <summary>What the app is shown in now.</summary>
        public static Language Current => current;
        public static IReadOnlyList<Language> Languages { get; private set; } = CreateLanguages([]);

        /// <summary>Adds the languages in the user's own folder.</summary>
        /// <returns>The files that couldn't be read, and why.</returns>
        public static List<(string File, string Problem)> LoadFrom(string folder)
        {
            var problems = new List<(string, string)>();
            var added = new List<Language>();

            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
                {
                    try
                    {
                        using var stream = File.OpenRead(file);
                        added.Add(Language.Read(stream));
                    }
                    catch (Exception ex)
                    {
                        // Written by hand, so one with a mistake shouldn't stop the others
                        problems.Add((Path.GetFileName(file), ex.Message));
                    }
                }
            }

            Languages = CreateLanguages(added);
            return problems;
        }

        /// <summary>
        /// Changes the text of {loc:Text}. For text made by code, ScreenText.Refresh and MainViewModel.ReloadViews follow it.
        /// </summary>
        public static void SetLanguage(string code)
        {
            current = Find(code);
            foreach (var text in texts.Values)
                text.Update();
        }

        [ThreadStatic]
        private static bool inEnglish;

        /// <summary>For a name which is shown in the user's language but also saved, so it is the same in all of them.</summary>
        public static string? InEnglish(Func<string?> getText)
        {
            inEnglish = true;
            try
            {
                return getText();
            }
            finally
            {
                inEnglish = false;
            }
        }

        public static string Get(string english)
        {
            if (inEnglish)
                return english;

            var language = current;
            return language.Code == TestLanguage.Code ? TestLanguage.Lengthen(english) : language.Translate(english);
        }

        /// <summary>
        /// Marks text which stays in English here, as it is compared or kept, and goes to Get where it is shown.
        /// Update-Phrases.ps1 looks for it.
        /// </summary>
        public static string Later(string english) => english;

        /// <summary>For text with values in it. The key is the text with numbered values, such as {0:N0} jumps.</summary>
        public static string Format(FormattableString english)
        {
            try
            {
                return string.Format(Get(english.Format), english.GetArguments());
            }
            catch (FormatException)
            {
                // The translation has a value wrong
                return english.ToString();
            }
        }

        /// <summary>
        /// For text with a number of things in it. English has one form for 1 and another for the rest. A language which
        /// has another for a few, such as Russian, puts both in the translation of the second: "{0} few|{0} many".
        /// </summary>
        public static string Count(long count, FormattableString one, FormattableString many)
        {
            var form = Plural.GetForm(Current.Code, Math.Abs(count));
            var english = form == PluralForm.One ? one : many;
            // Not translated yet, so it is in English and has to follow English
            if (Get(english.Format) == english.Format)
                english = count == 1 ? one : many;

            var parts = Get(english.Format).Split('|');

            try
            {
                return string.Format(form == PluralForm.Few ? parts[0] : parts[^1], english.GetArguments());
            }
            catch (FormatException)
            {
                return (count == 1 ? one : many).ToString();
            }
        }

        /// <summary>What an enum value is called, in the user's language.</summary>
        public static string GetText(this Enum value) => Get(value.GetEnumDescription());

        internal static LocalisedText GetLive(string english) => texts.GetOrAdd(english, x => new LocalisedText(x));

        private static Language Find(string code) => Languages.FirstOrDefault(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase)) ?? Language.English;

        private static List<Language> CreateLanguages(IEnumerable<Language> added)
        {
            var assembly = Assembly.GetExecutingAssembly();
            var found = new Dictionary<string, Language>(StringComparer.OrdinalIgnoreCase);

            foreach (var name in assembly.GetManifestResourceNames().Where(x => x.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                var language = Language.Read(stream);
                found[language.Code] = language;
            }

            foreach (var language in added)
                found[language.Code] = language;
            found.Remove(Language.English.Code);

            List<Language> languages = [Language.English, .. found.Values.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)];
#if DEBUG
            languages.Add(TestLanguage.Language);
#endif
            return languages;
        }
    }
}
