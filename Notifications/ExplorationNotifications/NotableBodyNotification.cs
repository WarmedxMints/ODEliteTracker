using ODEliteTracker.Models;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using System.ComponentModel;
using System.Windows;
using ToastNotifications.Core;

namespace ODEliteTracker.Notifications.ExplorationNotifications
{
    public class NotableBodyNotification : NotificationBase, INotifyPropertyChanged
    {
        public NotableBodyNotification(BodyNotification notification, SystemBody body, string header, List<string> messages, NotificationSettings settings, MessageOptions options) : base(string.Empty, options)
        {
            Options = options;
            Notification = notification;
            Header = header;
            Messages = [body.BodyName, .. messages];
            //BodyName = body.BodyName;

            var thinBorder = 2;
            var thickBorder = 6;

            switch (settings.Size)
            {
                case NotificationSize.Small:
                    thinBorder = 1;
                    thickBorder = 3;
                    ImageMinSize = 28;
                    break;
                case NotificationSize.Medium:
                    thinBorder = 2;
                    thickBorder = 6;
                    ImageMinSize = 48;
                    break;
                case NotificationSize.Large:
                    thinBorder = 3;
                    thickBorder = 9;
                    ImageMinSize = 64;
                    break;
            }

            switch (settings.DisplayRegion)
            {
                case ToastNotifications.Position.Corner.TopLeft:
                case ToastNotifications.Position.Corner.BottomLeft:
                    BorderThickness = new(thickBorder, thinBorder, thinBorder, thinBorder);
                    BorderStyle = Application.Current.TryFindResource("NotificationBorderStyleLeft") as Style;
                    break;
                default:
                    BorderThickness = new(thinBorder, thinBorder, thickBorder, thinBorder);
                    BorderStyle = Application.Current.TryFindResource("NotificationBorderStyle") as Style;
                    break;
            }

            ImageSource = notification switch
            {
                BodyNotification.GreenGasGiant => "/Assets/Exploration/NotificationIcons/saturn.png",
                BodyNotification.WideRings or BodyNotification.LandableWithRings =>"/Assets/Exploration/NotificationIcons/saturn.png",
                BodyNotification.NestedMoon => "/Assets/Exploration/NotificationIcons/nestedmoon.png",
                BodyNotification.ShepherdMoon => "/Assets/Exploration/NotificationIcons/shepherdmoon.png",
                BodyNotification.BioSignals => "/Assets/Exploration/NotificationIcons/exobtn.png",
                BodyNotification.GeoSignals => "/Assets/Exploration/NotificationIcons/volcano.png",
                BodyNotification.WorthMapping => "/Assets/Exploration/NotificationIcons/UCsmall.png",
                BodyNotification.MiningSignals => "/Assets/Exploration/NotificationIcons/pickaxe.png",
                _ => "/Assets/Exploration/NotificationIcons/planet.png",
            };
        }

        private NotableBodyNotificationPart? _displayPart;
        public override NotableBodyNotificationPart? DisplayPart => _displayPart ??= new(this);

        public new MessageOptions Options { get; }

        public double? HeaderFontSize => Options.FontSize * 1.2;

        public Thickness TextMargin => Options.FontSize is null ? new(0, 0, 0, 2) : new(0, 0, 0, (double)Options.FontSize / 7);
        public Thickness BorderThickness { get; }
        public Style? BorderStyle { get; }
        public BodyNotification Notification { get; }
        public string Header { get; }
        //public string BodyName { get; }
        public string ImageSource { get; }
        public List<string> Messages { get; }
        public double ImageMinSize { get; }
    }
}