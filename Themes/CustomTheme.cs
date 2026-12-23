namespace ODEliteTracker.Themes
{
    /// <summary>A theme the user has made.</summary>
    public sealed class CustomTheme
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        /// <summary>As in <see cref="ThemePalette.ToString"/>.</summary>
        public string Colours { get; set; } = string.Empty;
    }

    public sealed class CustomThemeSettings
    {
        public List<CustomTheme> Themes { get; set; } = [];
        /// <summary>Null when one of the built in ones is used.</summary>
        public Guid? Current { get; set; }
    }
}
