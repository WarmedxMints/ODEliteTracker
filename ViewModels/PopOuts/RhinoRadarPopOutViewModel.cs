using Newtonsoft.Json.Linq;
using ODEliteTracker.Controls;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Stores;
using ODMVVM.ViewModels;
using System.Windows.Media;

namespace ODEliteTracker.ViewModels.PopOuts
{
    public sealed class RhinoRadarPopOutViewModel(RigStore rigs) : PopOutViewModel
    {
        public override string Name => Loc.Get("Rhino Radar");
        public override bool IsLive => true;
        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.Radar);

        public RigStore Rigs { get; } = rigs;

        private double radarBackgroundOpacity = 0.6;
        public double RadarBackgroundOpacity
        {
            get => radarBackgroundOpacity;
            set
            {
                radarBackgroundOpacity = value;
                OnPropertyChanged(nameof(RadarBackgroundOpacity));
            }
        }

        private bool autoZoom = true;
        public bool AutoZoom
        {
            get => autoZoom;
            set
            {
                autoZoom = value;
                OnPropertyChanged(nameof(AutoZoom));
            }
        }

        private double radarRange = 125;
        public double RadarRange
        {
            get => radarRange;
            set
            {
                radarRange = value;
                OnPropertyChanged(nameof(RadarRange));
            }
        }

        private bool showButtons = true;
        public bool ShowButtons
        {
            get => showButtons;
            set
            {
                showButtons = value;
                OnPropertyChanged(nameof(ShowButtons));
            }
        }

        protected override void ParamsUpdated()
        {
            if (AdditionalSettings == null)
                return;

            AutoZoom = AdditionalSettings.Value<bool?>(nameof(AutoZoom)) ?? AutoZoom;
            ShowButtons = AdditionalSettings.Value<bool?>(nameof(ShowButtons)) ?? ShowButtons;
            RadarRange = AdditionalSettings.Value<double?>(nameof(RadarRange)) ?? RadarRange;
            RadarBackgroundOpacity = AdditionalSettings.Value<double?>(nameof(RadarBackgroundOpacity)) ?? RadarBackgroundOpacity;
        }

        internal override JObject? GetAdditionalSettings() => new()
        {
            [nameof(AutoZoom)] = AutoZoom,
            [nameof(ShowButtons)] = ShowButtons,
            [nameof(RadarRange)] = RadarRange,
            [nameof(RadarBackgroundOpacity)] = RadarBackgroundOpacity
        };

        internal override void OnResetPosition(object? obj) => ODWindowPosition.ResetWindowPosition(Position, 350, 480);
    }
}
