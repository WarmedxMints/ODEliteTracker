using ODEliteTracker.Themes;
using ODMVVM.ViewModels;
using System.Windows;

namespace ODEliteTracker.Notifications.Themes
{
    public sealed class NotificationThemeManager : ODObservableObject
    {
        public NotificationThemeManager(ThemeManager appTheme)
        {
            this.appTheme = appTheme;
            appTheme.PaletteChanged += (_, _) =>
            {
                if (CurrentTheme == NotificationTheme.MatchApp)
                    SetTheme(CurrentTheme);
            };
        }

        private readonly ThemeManager appTheme;

        private NotificationTheme currentTheme;
        public NotificationTheme CurrentTheme
        {
            get => currentTheme;
            set
            {
                currentTheme = value;
                OnPropertyChanged(nameof(CurrentTheme));
            }
        }

        public void SetTheme(NotificationTheme theme)
        {
            if (Application.Current.Resources.MergedDictionaries.OfType<NotificationThemeDictionary>().FirstOrDefault() is { } dictionary)
            {
                CurrentTheme = theme;
                dictionary.Apply(theme, appTheme.Palette);
            }
        }
    }
}
