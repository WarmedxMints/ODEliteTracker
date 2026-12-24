using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Settings;
using System.Windows;
using ToastNotifications.Core;

namespace ODEliteTracker.Notifications.ExplorationNotifications
{
    public record CodexNotificationItem(string Name, bool NewSpecies);
    public sealed class NewCodexEntriesNotification : NotificationBase
    {
        public NewCodexEntriesNotification(NotificationSettings settings,
                                           MessageOptions options,
                                           string bodyName,
                                           Dictionary<string, bool> newEntries,
                                           string message,
                                           string? currentSystemRegion) : base(message, options)
        {
            this.settings = settings;
            Options = options;
            BodyName = bodyName;
            Region = Loc.Format($"In {currentSystemRegion}");
            NewEntries = [.. newEntries.Select(x => new CodexNotificationItem(x.Key, x.Value))]; ;
            var thinBorder = 2;
            var thickBorder = 6;

            switch (settings.Size)
            {
                case NotificationSize.Small:
                    thinBorder = 1;
                    thickBorder = 3;
                    break;
                case NotificationSize.Medium:
                    thinBorder = 2;
                    thickBorder = 6;
                    break;
                case NotificationSize.Large:
                    thinBorder = 3;
                    thickBorder = 9;
                    break;
            }

            switch (settings.DisplayRegion)
            {
                case ToastNotifications.Position.Corner.TopLeft:
                case ToastNotifications.Position.Corner.BottomLeft:
                    BorderThickness = new(thickBorder, thinBorder, thinBorder, thinBorder);
                    BorderStyle = System.Windows.Application.Current.TryFindResource("NotificationBorderStyleLeft") as Style;
                    break;
                default:
                    BorderThickness = new(thinBorder, thinBorder, thickBorder, thinBorder);
                    BorderStyle = System.Windows.Application.Current.TryFindResource("NotificationBorderStyle") as Style;
                    break;
            }
        }

        private NewCodexEntriesNotificationPart? _displayPart;
        private readonly NotificationSettings settings;
        public new MessageOptions Options { get; }
        public string BodyName { get; }
        public string? Region { get; }
        public List<CodexNotificationItem> NewEntries { get; }

        public override NewCodexEntriesNotificationPart? DisplayPart => _displayPart ??= new(this);
        public Thickness BorderThickness { get; }
        public Style? BorderStyle { get; }
        public double? HeaderFontSize => Options.FontSize * 1.3;
        public Thickness TextMargin => Options.FontSize is null ? new(0, 2, 0, 2) : new(0, 3, 0, (double)Options.FontSize / 7);
    }
}