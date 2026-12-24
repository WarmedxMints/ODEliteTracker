using Newtonsoft.Json;
using System.IO;

namespace ODEliteTracker.Localisation
{
    /// <summary>A language the app can be shown in. The English text is the key, so anything missing is shown in English.</summary>
    public sealed class Language
    {
        public static Language English { get; } = new() { Code = "en", Name = "English" };

        /// <summary>Such as de or pt-BR. A user's file replaces the app's own with the same code.</summary>
        [JsonProperty("code", Required = Required.Always)]
        public string Code { get; init; } = string.Empty;
        /// <summary>In the language itself, as that is what its speakers look for.</summary>
        [JsonProperty("name", Required = Required.Always)]
        public string Name { get; init; } = string.Empty;
        [JsonProperty("author")]
        public string Author { get; init; } = string.Empty;
        [JsonProperty("texts")]
        public Dictionary<string, string> Texts { get; init; } = [];

        private HashSet<char>? letters;
        /// <summary>Every letter it uses, which a font has to have.</summary>
        [JsonIgnore]
        public IReadOnlySet<char> Letters => letters ??= [.. Texts.Values.Append(Name).SelectMany(x => x).Where(char.IsLetter)];

        /// <summary>Spaces and new lines at the ends aren't part of the phrase, so that translators can't lose them.</summary>
        public string Translate(string english)
        {
            var phrase = english.Trim();
            if (!Texts.TryGetValue(phrase, out var text) || text.Length == 0)
                return english;
            if (phrase.Length == english.Length)
                return text;

            var start = english.Length - english.TrimStart().Length;
            return string.Concat(english.AsSpan(0, start), text, english.AsSpan(start + phrase.Length));
        }

        public static Language Read(Stream stream)
        {
            using var reader = new StreamReader(stream);
            var language = JsonConvert.DeserializeObject<Language>(reader.ReadToEnd()) ?? throw new JsonSerializationException("The language file is empty");

            // Written by hand, so a text can be null, which is the same as leaving it out
            return new()
            {
                Code = language.Code,
                Name = language.Name,
                Author = language.Author ?? string.Empty,
                Texts = (language.Texts ?? []).Where(x => x.Value is not null).ToDictionary()
            };
        }

        public override string ToString() => Name;
    }
}
