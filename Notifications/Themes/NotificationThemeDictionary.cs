using ODEliteTracker.Themes;
using System.Windows;
using System.Windows.Media;

namespace ODEliteTracker.Notifications.Themes
{
    public enum NotificationTheme
    {
        Elite,
        OD,
        Dark,
        Light,
        /// <summary>The same colours as the rest of the app.</summary>
        MatchApp,
    }

    public sealed class NotificationThemeDictionary : ResourceDictionary
    {
        // The designer has this one too
        public NotificationThemeDictionary() => Apply(NotificationTheme.Elite, ThemePalette.OD);

        /// <param name="app">What the app is using.</param>
        public void Apply(NotificationTheme theme, ThemePalette app)
        {
            var name = theme switch
            {
                NotificationTheme.OD or NotificationTheme.MatchApp => "ODNotificationTheme",
                NotificationTheme.Dark => "DarkNotificationTheme",
                NotificationTheme.Light => "LightNotificationTheme",
                _ => "EliteStyleNotificationTheme",
            };
            var resources = new ResourceDictionary { Source = new Uri($"pack://application:,,,/ODEliteTracker;component/Notifications/Themes/{name}.xaml", UriKind.Absolute) };

            if (theme == NotificationTheme.MatchApp)
            {
                void Set(string key, ThemeColour colour)
                {
                    var brush = new SolidColorBrush(app[colour]);
                    brush.Freeze();
                    resources[key] = brush;
                }
                Set("NotifcationBorder", ThemeColour.Borders);
                Set("NotificationForeground", ThemeColour.Text);
                Set("NotificationHeaderColour", ThemeColour.Headings);
                Set("NotificationBackground", ThemeColour.Panels);
            }

            if (MergedDictionaries.Count == 0)
                MergedDictionaries.Add(resources);
            else
                MergedDictionaries[0] = resources;
        }
    }
}
