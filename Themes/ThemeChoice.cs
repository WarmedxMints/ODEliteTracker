using ODEliteTracker.Localisation;
namespace ODEliteTracker.Themes
{
    /// <summary>A theme that can be picked, either built in or one the user has made.</summary>
    public sealed record ThemeChoice(string Name, Theme BuiltIn, CustomTheme? Custom)
    {
        public ThemePalette Palette => ThemePalette.Parse(Custom?.Colours) ?? ThemePalette.Get(BuiltIn);

        public override string ToString() => Custom is null ? Loc.Get(Name) : Name;
    }
}
