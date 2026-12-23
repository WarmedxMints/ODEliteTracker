using ODMVVM.ViewModels;
using System.Windows;

namespace ODEliteTracker.Themes.Overlay
{
    public sealed class OverlayThemeManager : ODObservableObject
    {
        public OverlayThemeManager(ThemeManager appTheme)
        {
            this.appTheme = appTheme;
            appTheme.PaletteChanged += (_, _) =>
            {
                if (CurrentTheme == OverlayTheme.MatchApp)
                    SetTheme(CurrentTheme);
            };
        }

        private readonly ThemeManager appTheme;

        private OverlayTheme currentTheme;
        public OverlayTheme CurrentTheme
        {
            get => currentTheme;
            set
            {
                currentTheme = value;
                OnPropertyChanged(nameof(CurrentTheme));
            }
        }

        public void SetTheme(OverlayTheme theme)
        {
            if (Application.Current.Resources.MergedDictionaries.OfType<OverlayThemeDictionary>().FirstOrDefault() is { } dictionary)
            {
                CurrentTheme = theme;
                dictionary.Apply(theme, appTheme.Palette);
            }
        }
    }
}
