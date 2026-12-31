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
                UpdateCompassVis();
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
                UpdateCompassVis();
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
                UpdateCompassVis();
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

        private bool hideInShip;
        public bool HideInShip
        {
            get => hideInShip;
            set
            {
                hideInShip = value;
                OnPropertyChanged(nameof(HideInShip));
                UpdateCompassVis();
            }
        }

        private bool hideWhenNoTarget;
        public bool HideWhenNoTarget
        {
            get => hideWhenNoTarget;
            set
            {
                hideWhenNoTarget = value;
                OnPropertyChanged(nameof(HideWhenNoTarget));
                UpdateCompassVis();
            }
        }

        private bool clearTargetWhenLeavingBody;
        public bool ClearTargetWhenLeavingBody
        {
            get => clearTargetWhenLeavingBody;
            set
            {
                clearTargetWhenLeavingBody = value;
                OnPropertyChanged(nameof(ClearTargetWhenLeavingBody));
            }
        }

        private bool showAngleWithArrow;
        public bool ShowAngleWithArrow
        {
            get => showAngleWithArrow;
            set
            {
                showAngleWithArrow = value;
                OnPropertyChanged(nameof(ShowAngleWithArrow));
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
            ShowAngleWithArrow = settings.Bools.HasFlag(CompassBools.ShowAngleWithArrow);
            HideInShip = settings.Bools.HasFlag(CompassBools.HideWhenInShip);
            HideWhenNoTarget = settings.Bools.HasFlag(CompassBools.HideWhenNoTarget);
            ClearTargetWhenLeavingBody = settings.Bools.HasFlag(CompassBools.ClearTargetWhenLeavingBody);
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

            if (ShowAngleWithArrow)
                bools |= CompassBools.ShowAngleWithArrow;

            if (HideInShip)
                bools |= CompassBools.HideWhenInShip;

            if (HideWhenNoTarget)
                bools |= CompassBools.HideWhenNoTarget;

            if (ClearTargetWhenLeavingBody)
                bools |= CompassBools.ClearTargetWhenLeavingBody;

            return new CompassSettings()
            {
                Bools = bools,
            };
        }

        // Kept so a change of settings shows straight away, as the game writes nothing while we are still
        private bool hasLatLong;
        private bool onFoot;
        private bool inSrv;
        private bool inShip;
        private bool hasTarget;

        internal void SetCompassVis(bool hasLatLong, bool onFoot, bool inSrv, bool inShip)
        {
            this.hasLatLong = hasLatLong;
            this.onFoot = onFoot;
            this.inSrv = inSrv;
            this.inShip = inShip;
            UpdateCompassVis();
        }

        internal void SetHasTarget(bool hasTarget)
        {
            this.hasTarget = hasTarget;
            UpdateCompassVis();
        }

        private void UpdateCompassVis()
        {
            var isHidden = !hasLatLong && HideWhenNoLatLon
                || onFoot && HideOnFoot
                || inSrv && HideInSrv
                || inShip && HideInShip
                || !hasTarget && HideWhenNoTarget;

            CompassVis = isHidden ? Visibility.Hidden : Visibility.Visible;
        }
    }
}
