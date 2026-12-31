using ODEliteTracker.Controls;
using ODEliteTracker.Models.Settings;
using ODMVVM.Commands;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows;
using ToastNotifications.Core;

namespace ODEliteTracker.Notifications
{
    public sealed class BasicNotification : NotificationBase
    {
        public BasicNotification(string message, MessageOptions options, NotificationArgs args, NotificationSettings settings) : base(message, options)
        {
            Args = args;
            ClickCommand = new ODRelayCommand(OnClick);

            switch (args.Type)
            {
                case NotificationOptions.Station:
                    if (args.Text.Length == 0)
                    {
                        Icon = NotificationIcons.CoriolisSimple;
                        break;
                    }
                    if (args.Text.Length > 1 && args.Text[1] == "Brewer Corporation")
                    {
                        Icon = NotificationIcons.Construction;
                        break;
                    }

                    Icon = args.StationType switch
                    {
                        "Fleet Carrier" => NotificationIcons.Carrier,
                        "Coriolis" => NotificationIcons.Coriolis,
                        "Orbis" => NotificationIcons.Orbis,
                        "Outpost" or "Scientific Outpost" => NotificationIcons.Outpost,
                        "Ocellus" => NotificationIcons.Ocellus,
                        "Surface Port" or "Crater Port" => NotificationIcons.SurfacePort,
                        "Odyssey Settlement" => NotificationIcons.OdysseySettlement,
                        "Mega Ship" or "Civilian Mega Ship" => NotificationIcons.MegaShip,
                        "Construction Depot" => NotificationIcons.Construction,
                        "Asteroid Base" => NotificationIcons.AsteroidBase,
                        "Dodec" => NotificationIcons.Dodec,
                        _ => NotificationIcons.CoriolisSimple,
                    };
                    break;
                default:
                case NotificationOptions.System:
                    Icon = NotificationIcons.Orbits;
                    break;

                case NotificationOptions.CopyToClipboard:
                    Icon = AppIcons.Clipboard;
                    break;
                case NotificationOptions.FleetCarrierReady:
                    Icon = NotificationIcons.Carrier;
                    break;
                case NotificationOptions.SqaudCarrierReady:
                    Icon = NotificationIcons.SquadronCarrier;
                    break;
                case NotificationOptions.Crime:
                    Icon = NotificationIcons.Skull;
                    break;
                case NotificationOptions.SpanshRefuel:
                    Icon = NotificationIcons.Refuel;
                    break;
                case NotificationOptions.WebServer:
                    Icon = NotificationIcons.WebServer;
                    break;
                case NotificationOptions.FarRig:
                    Icon = NotificationIcons.Rig;
                    break;
            }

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
                    BorderStyle = Application.Current.TryFindResource("NotificationBorderStyleLeft") as Style;
                    break;
                default:
                    BorderThickness = new(thinBorder, thinBorder, thickBorder, thinBorder);
                    BorderStyle = Application.Current.TryFindResource("NotificationBorderStyle") as Style;
                    break;
            }
        }

        private BasicNotificationPart? _displayPart;
        public override NotificationDisplayPart DisplayPart => _displayPart ??= new BasicNotificationPart(this);

        public ICommand ClickCommand { get; }
        public NotificationArgs Args { get; }
        public Geometry Icon { get; }
        public double? HeaderFontSize => Options.FontSize * 1.2;
        public Thickness TextMargin => Options.FontSize is null ? new(0, 0, 0, 2) : new(0, 0, 0, (double)Options.FontSize / 7);
        public Thickness BorderThickness { get; }
        public Style? BorderStyle { get; }

        private void OnClick(object? obj)
        {
            Options.NotificationClickAction.Invoke(this);
        }
    }
}