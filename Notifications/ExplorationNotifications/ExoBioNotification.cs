using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Stores;
using System.Windows;
using ToastNotifications.Core;

namespace ODEliteTracker.Notifications.ExplorationNotifications
{
    public sealed class ExoBioNotification : NotificationBase
    {
        public ExoBioNotification(OrganicScanItem item, string header, NotificationSettings settings, MessageOptions options, SettingsStore store, string message = "") : base(message, options)
        {
            this.item = item;
            this.header = header;
            this.settings = settings;
            Options = options;
            this.store = store;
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

        private ExoBioNotificationPart? _displayPart;
        private readonly OrganicScanItem item;
        private readonly string header;
        private readonly NotificationSettings settings;
        private readonly SettingsStore store;

        public override NotificationDisplayPart? DisplayPart => _displayPart ??= new(this);

        public new MessageOptions Options { get; }
        public string Header => string.IsNullOrEmpty(header) ? ItemName : $"{header}\n{ItemName}";
        public string ItemName
        {
            get
            {
                if (item.Info is null)
                    return string.Empty;

                var confirmed = item.Variants.FirstOrDefault(x => x.Confirmed);

                if (confirmed == null)
                {
                    return $"{item.SpeciesLocalised}";
                }
                return confirmed.EnglishName;
            }
        }
        public string EstimatedValue => Loc.Format($"Estimated Value : {item.TotalValue:N0} cr");
        public string ScanStage => item.ScanStage switch
        {
            EliteJournalReader.OrganicScanStage.Codex => Loc.Get("Codex Scan"),
            EliteJournalReader.OrganicScanStage.Log => Loc.Get("Logged"),
            EliteJournalReader.OrganicScanStage.Sample => Loc.Get("Sampled"),
            EliteJournalReader.OrganicScanStage.Analyse => Loc.Get("Analysed"),
            _ => string.Empty
        };
        public string ColonyRange => store.ExplorationViewSettings.DistanceUnit switch
        {
            Distance.Miles => item.Info is null ? string.Empty : Loc.Format($"Colony Range : {item.Info.ColonyRange * 3.280839895:N0} ft"),
            _ => item.Info is null ? string.Empty : Loc.Format($"Colony Range : {item.Info.ColonyRange:N0} m"),
        };
        public double? HeaderFontSize => Options.FontSize * 1.3;

        public Thickness TextMargin => Options.FontSize is null ? new(0, 0, 0, 2) : new(0, 0, 0, (double)Options.FontSize / 7);
        public Thickness BorderThickness { get; }
        public Style? BorderStyle { get; }
    }
}