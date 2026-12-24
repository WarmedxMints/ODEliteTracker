using ODEliteTracker.Models.Settings;
using ODMVVM.ViewModels;
using System.Windows;

namespace ODEliteTracker.ViewModels.ModelViews.Compass
{
    public sealed class CompassSettingsViewModel : ODObservableObject
    {
        private bool hideInSrv;
        public bool HideInSrv
        {
            get => hideInSrv;
            set
            {
                hideInSrv = value;
                OnPropertyChanged(nameof(HideInSrv));
            }
        }

        private bool hideOnFoot;
        public bool HideOnFoot
        {
            get => hideOnFoot;
            set
            {
                hideOnFoot = value;
                OnPropertyChanged(nameof(HideOnFoot));
            }
        }

        private bool hideWhenNoLatLon;
        public bool HideWhenNoLatLon
        {
            get => hideWhenNoLatLon;
            set
            {
                hideWhenNoLatLon = value;
                OnPropertyChanged(nameof(HideWhenNoLatLon));
                SetCompassVis(false, false, false);
            }
        }

        private bool hideTargetInfo = true;
        public bool HideTargetInfo
        {
            get => hideTargetInfo;
            set
            {
                hideTargetInfo = value;
                OnPropertyChanged(nameof(HideTargetInfo));
            }
        }

        private Visibility compassVis = Visibility.Hidden;
        public Visibility CompassVis
        {
            get => compassVis;
            set
            {
                compassVis = value;
                OnPropertyChanged(nameof(CompassVis));
            }
        }

        public void LoadSettings(CompassSettings settings)
        {
            HideInSrv = settings.Bools.HasFlag(CompassBools.HideWhenInSRV);
            HideOnFoot = settings.Bools.HasFlag(CompassBools.HideWhenOnFoot);
            HideWhenNoLatLon = settings.Bools.HasFlag(CompassBools.HideWhenNoLongLat);
            HideTargetInfo = !settings.Bools.HasFlag(CompassBools.ShowTargetWhenNotActive);
        }

        public CompassSettings GetSettings()
        {
            var bools = CompassBools.None;

            if (HideInSrv)
                bools |= CompassBools.HideWhenInSRV;

            if (HideOnFoot)
                bools |= CompassBools.HideWhenOnFoot;

            if (hideWhenNoLatLon)
                bools |= CompassBools.HideWhenNoLongLat;

            if (!HideTargetInfo)
                bools |= CompassBools.ShowTargetWhenNotActive;

            return new CompassSettings()
            {
                Bools = bools,
            };
        }

        internal void SetCompassVis(bool hasLatLong, bool onFoot, bool inSrv)
        {
            if (!hasLatLong && HideWhenNoLatLon
                || onFoot && HideOnFoot
                || inSrv && HideInSrv)
            {
                CompassVis = Visibility.Hidden;
                return;
            }

            CompassVis = Visibility.Visible;
        }
    }
}