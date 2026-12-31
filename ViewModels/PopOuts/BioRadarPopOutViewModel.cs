using ODEliteTracker.Controls;
using System.Windows.Media;
using EliteJournalReader;
using EliteJournalReader.Events;
using Newtonsoft.Json.Linq;
using ODCompass;
using ODEliteTracker.Controls.Exploration;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Stores;
using ODMVVM.ViewModels;
using System.Windows;

namespace ODEliteTracker.ViewModels.PopOuts
{
    public sealed class BioRadarPopOutViewModel : PopOutViewModel
    {
        private readonly SharedDataStore _sharedDataStore;
        private readonly SettingsStore settings;
        private bool _isLive;
        private bool HasValidPlayerPosition =>
            Math.Abs(_playerLatitude) > 0.001 || Math.Abs(_playerLongitude) > 0.001;
        public BioRadarPopOutViewModel(SharedDataStore sharedDataStore, SettingsStore settings)
        {
            _sharedDataStore = sharedDataStore;
            this.settings = settings;
            //_explorationLease = pool.Acquire<ExplorationViewContainer>();
            //Exploration.Initialise();
            _sharedDataStore.SurfaceStatusUpdated.Subscribe(OnSurfaceStatusUpdated);
            _sharedDataStore.OnBioDataUpdated.Subscribe(OnBioDataUpdated);
            //Exploration.CurrentSystemChanged.Subscribe(OnCurrentSystemChanged);
            _sharedDataStore.RadarVehiclePinUpdated.Subscribe(OnRadarVehilceUpdated);
            settings.ExplorationViewSettings.DistanceUnitChanged.Subscribe(OnDistanceUnitChanged);
            settings.ExplorationViewSettings.RadarDegreesChanged.Subscribe(OnDegreesChanged);
            if (_sharedDataStore.IsLive)
            {
                _isLive = true;
                OnModelLive();
                if (_sharedDataStore.LastSurfaceStatus is { } status)
                    OnSurfaceStatusUpdated(this, status);
                RebuildBlips();
                RefreshVehiclePins();
            }
            else
            {
                _sharedDataStore.StoreLive.Subscribe(OnStoreLive);
            }
        }

        public override string Name => Loc.Get("Bio Radar");
        public override bool IsLive => _isLive;
        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.Radar);
        /// <summary>For every radar.</summary>
        public bool ShowDegrees
        {
            get => settings.ExplorationViewSettings.RadarDegrees;
            set => settings.ExplorationViewSettings.RadarDegrees = value;
        }
        public bool UseImperialUnits => settings.ExplorationViewSettings.DistanceUnit == Distance.Miles;
        private double _heading;
        public double Heading
        {
            get => _heading;
            set
            {
                if (Math.Abs(_heading - value) < 0.05) return;
                _heading = value;
                OnPropertyChanged(nameof(Heading));
            }
        }

        private double _playerLatitude;
        public double PlayerLatitude
        {
            get => _playerLatitude;
            set
            {
                if (Math.Abs(_playerLatitude - value) < 1e-7) return;
                _playerLatitude = value;
                OnPropertyChanged(nameof(PlayerLatitude));
            }
        }

        private double _playerLongitude;
        public double PlayerLongitude
        {
            get => _playerLongitude;
            set
            {
                if (Math.Abs(_playerLongitude - value) < 1e-7) return;
                _playerLongitude = value;
                OnPropertyChanged(nameof(PlayerLongitude));
            }
        }

        private double _planetRadius;
        public double PlanetRadius
        {
            get => _planetRadius;
            set
            {
                if (Math.Abs(_planetRadius - value) < 0.1) return;
                _planetRadius = value;
                OnPropertyChanged(nameof(PlanetRadius));
            }
        }

        private double _clonalRangeMeters;
        public double ClonalRangeMeters
        {
            get => _clonalRangeMeters;
            set
            {
                if (Math.Abs(_clonalRangeMeters - value) < 0.1) return;
                _clonalRangeMeters = value;
                OnPropertyChanged(nameof(ClonalRangeMeters));
            }
        }

        private IReadOnlyList<BioRadarBlip> _blips = [];
        public IReadOnlyList<BioRadarBlip> Blips
        {
            get => _blips;
            set
            {
                _blips = value;
                OnPropertyChanged(nameof(Blips));
            }
        }
        private IReadOnlyList<RadarVehiclePin> _vehiclePins = [];
        public IReadOnlyList<RadarVehiclePin> VehiclePins
        {
            get => _vehiclePins;
            set
            {
                _vehiclePins = value;
                OnPropertyChanged(nameof(VehiclePins));
            }
        }

        private void RefreshVehiclePins()
        {
            if (!HasValidPlayerPosition)
            {
                VehiclePins = [];
                return;
            }

            var list = new List<RadarVehiclePin>(2);
            if (_sharedDataStore.ParkedShipPin is { } ship) list.Add(ship);
            list.AddRange(_sharedDataStore.ParkedSrvPins);
            if (_sharedDataStore.ParkedNomadPin is { } nomad) list.Add(nomad);
            VehiclePins = list;
        }

        #region Persistant settings
        private double _radarBackgroundOpacity = 0.6;
        public double RadarBackgroundOpacity
        {
            get => _radarBackgroundOpacity;
            set
            {
                if (Math.Abs(_radarBackgroundOpacity - value) < 0.005) return;
                _radarBackgroundOpacity = value;
                OnPropertyChanged(nameof(RadarBackgroundOpacity));
            }
        }
        private bool _autoZoom = true;
        public bool AutoZoom
        {
            get => _autoZoom;
            set
            {
                if (_autoZoom == value) return;
                _autoZoom = value;
                OnPropertyChanged(nameof(AutoZoom));
            }
        }
        private bool hideCompleted = true;
        public bool HideCompleted
        {
            get => hideCompleted;
            set
            {
                if (hideCompleted == value)
                    return;
                hideCompleted = value;
                RebuildBlips();
                OnPropertyChanged(nameof(hideCompleted));
            }
        }
        private double _radarRangeMeters = 300.0;
        public double RadarRangeMeters
        {
            get => _radarRangeMeters;
            set
            {
                if (Math.Abs(_radarRangeMeters - value) < 0.1) return;
                _radarRangeMeters = value;
                OnPropertyChanged(nameof(RadarRangeMeters));
            }
        }
        protected override void ParamsUpdated()
        {
            if (AdditionalSettings == null)
                return;

            if (AdditionalSettings["AutoZoom"]?.Type == JTokenType.Boolean)
                AutoZoom = AdditionalSettings["AutoZoom"]!.Value<bool>();

            if (AdditionalSettings["HideCompleted"]?.Type == JTokenType.Boolean)
                HideCompleted = AdditionalSettings["HideCompleted"]!.Value<bool>();

            if (AdditionalSettings["RadarRangeMeters"]?.Type is JTokenType.Float or JTokenType.Integer)
                RadarRangeMeters = AdditionalSettings["RadarRangeMeters"]!.Value<double>();

            if (AdditionalSettings["RadarBackgroundOpacity"]?.Type is JTokenType.Float or JTokenType.Integer)
                RadarBackgroundOpacity = Math.Clamp(AdditionalSettings["RadarBackgroundOpacity"]!.Value<double>(), 0.0, 1.0);
        }
        internal override JObject? GetAdditionalSettings()
        {
            return new JObject
            {
                ["AutoZoom"] = AutoZoom,
                ["HideCompleted"] = HideCompleted,
                ["RadarRangeMeters"] = RadarRangeMeters,
                ["RadarBackgroundOpacity"] = RadarBackgroundOpacity
            };
        }
        #endregion

        private Visibility radarVisibility;
        public Visibility RadarVisibilty
        {
            get => radarVisibility;
            set
            {
                if (radarVisibility == value)
                    return;
                radarVisibility = value;
                OnPropertyChanged(nameof(RadarVisibilty));
            }
        }
        private void OnDegreesChanged(object? sender, bool e) => OnPropertyChanged(nameof(ShowDegrees));
        private void OnDistanceUnitChanged(object? sender, Distance e) => OnPropertyChanged(nameof(UseImperialUnits));

        private void OnStoreLive(object? sender, bool e)
        {
            if (!e)
                return;

            _sharedDataStore.StoreLive.Unsubscribe(OnStoreLive);
            _isLive = true;
            OnModelLive();
            RebuildBlips();
            RefreshVehiclePins();
        }

        private void OnBioDataUpdated(object? sender, OrganicScanItem e)
        {
            RebuildBlips();
        }

        private void OnSurfaceStatusUpdated(object? sender, StatusFileEvent e)
        {
            var showRadar = e.Flags.HasFlag(StatusFlags.HasLatLong)
                    || e.Flags2.HasFlag(MoreStatusFlags.OnFootOnPlanet)
                    || e.Flags.HasFlag(StatusFlags.InSRV);

            RadarVisibilty = showRadar ? Visibility.Visible : Visibility.Hidden;

            if (!showRadar)
            {
                VehiclePins = [];
                return;
            }

            Heading = e.Heading;
            PlayerLatitude = e.Latitude;
            PlayerLongitude = e.Longitude;
            PlanetRadius = e.PlanetRadius;

            RefreshVehiclePins();

            if (_sharedDataStore.CurrentBody != null)
            {
                RebuildBlips();
            }
        }
        private void OnRadarVehilceUpdated(object? sender, RadarVehiclePin? e)
        {
            RefreshVehiclePins();
        }

        private void RebuildBlips()
        {
            if (!HasValidPlayerPosition)
            {
                Blips = [];
                return;
            }
            var body = _sharedDataStore.CurrentBody;

            //if (PlanetRadius <= 0 && body?.Radius > 0)
            //    PlanetRadius = body.Radius;

            if (body?.OrganicScanItems is not { Count: > 0 } items)
            {
                ClonalRangeMeters = 0;
                Blips = Array.Empty<BioRadarBlip>();
                return;
            }

            var activeItem = _sharedDataStore.CurrentBioItem is { ScanStage: > OrganicScanStage.Codex and < OrganicScanStage.Analyse } current
                ? items.FirstOrDefault(x => string.Equals(x.SpeciesCodex, current.SpeciesCodex, StringComparison.OrdinalIgnoreCase))
                : items.FirstOrDefault(x => x.ScanStage is > OrganicScanStage.Codex and < OrganicScanStage.Analyse);

            ClonalRangeMeters = activeItem?.Info?.ColonyRange ?? 0;

            // Collect positions of already-taken samples for the active species so nearby Codex sightings can be hidden
            var activeSampleLocations = (activeItem != null && ClonalRangeMeters > 0 && PlanetRadius > 0)
                ? activeItem.ScanLocations
                    .Where(l => l.HasPos && l.ScanStage is > OrganicScanStage.Codex and < OrganicScanStage.Analyse)
                    .ToList()
                : [];

            var blips = new List<BioRadarBlip>();
            foreach (var item in items)
            {
                bool isCompleted = item.ScanStage == OrganicScanStage.Analyse;
                if (isCompleted && HideCompleted)
                    continue;

                bool isActive = activeItem != null &&
                                string.Equals(item.SpeciesCodex, activeItem.SpeciesCodex, StringComparison.OrdinalIgnoreCase);
                string displayName = item.SpeciesEnglish;
                var genusName = string.IsNullOrEmpty(item.GenusLocalised) ? item.GenusEnglish : item.GenusLocalised;

                foreach (var loc in item.ScanLocations)
                {
                    if (!loc.HasPos)
                        continue;

                    if (loc.ScanStage < OrganicScanStage.Codex)
                        continue;

                    bool isCodex = loc.ScanStage == OrganicScanStage.Codex;

                    // Always hide Codex sightings once the species scan is completed
                    if (isCompleted && isCodex)
                        continue;

                    // For the active species, hide Codex sightings within colony range of an existing sample
                    if (isActive && isCodex && activeSampleLocations.Count > 0)
                    {
                        bool withinColonyRange = activeSampleLocations.Any(sample =>
                            CompassMath.CalculateDistance(loc.Latitude, loc.Longitude, sample.Latitude, sample.Longitude, PlanetRadius) < ClonalRangeMeters);

                        if (withinColonyRange)
                            continue;
                    }

                    blips.Add(new BioRadarBlip(
                        Latitude: loc.Latitude,
                        Longitude: loc.Longitude,
                        SpeciesName: displayName,
                        Genus: genusName,
                        IsCodexScan: isCodex,
                        IsActiveSpecies: isActive,
                        IsCompleted: isCompleted));
                }
            }

            Blips = blips;
        }
        //private void RebuildBlips()
        //{
        //    if (!HasValidPlayerPosition)
        //    {
        //        Blips = [];
        //        return;
        //    }
        //    var body = _sharedDataStore.CurrentBody;

        //    if (PlanetRadius <= 0 && body?.Radius > 0)
        //        PlanetRadius = body.Radius;

        //    if (body?.OrganicScanItems is not { Count: > 0 } items)
        //    {
        //        ClonalRangeMeters = 0;
        //        Blips = Array.Empty<BioRadarBlip>();
        //        return;
        //    }

        //    var activeItem = _sharedDataStore.CurrentBioItem is { ScanStage: > OrganicScanStage.Codex and < OrganicScanStage.Analyse } current
        //        ? items.FirstOrDefault(x => string.Equals(x.SpeciesCodex, current.SpeciesCodex, StringComparison.OrdinalIgnoreCase))
        //        : items.FirstOrDefault(x => x.ScanStage is > OrganicScanStage.Codex and < OrganicScanStage.Analyse);

        //    ClonalRangeMeters = activeItem?.Info?.ColonyRange ?? 0;

        //    var blips = new List<BioRadarBlip>();
        //    foreach (var item in items)
        //    {
        //        bool isCompleted = item.ScanStage == OrganicScanStage.Analyse;
        //        if (isCompleted && HideCompleted)
        //            continue;
        //        bool isActive = activeItem != null &&
        //                        string.Equals(item.SpeciesCodex, activeItem.SpeciesCodex, StringComparison.OrdinalIgnoreCase);
        //        string displayName = item.SpeciesEnglish;

        //        foreach (var loc in item.ScanLocations)
        //        {
        //            if (!loc.HasPos)
        //                continue;

        //            // Only show a Codex sighting blip while the species is still in the Codex stage
        //            // (hides it once Log/Sample/Analyse starts OR if a MultiChoice genus resets it to Prediction)
        //            if (loc.ScanStage < OrganicScanStage.Codex/* && item.ScanStage != OrganicScanStage.Codex*/)
        //                continue;

        //            var name = string.IsNullOrEmpty(item.GenusLocalised) ? item.GenusEnglish : item.GenusLocalised;
        //            blips.Add(new BioRadarBlip(
        //                Latitude: loc.Latitude,
        //                Longitude: loc.Longitude,
        //                SpeciesName: displayName,
        //                Genus: name,
        //                IsCodexScan: loc.ScanStage == OrganicScanStage.Codex,
        //                IsActiveSpecies: isActive,
        //                IsCompleted: isCompleted));
        //        }
        //    }

        //    Blips = blips;
        //}

        internal override void OnResetPosition(object? obj)
        {
            ODWindowPosition.ResetWindowPosition(Position, 350, 350);
        }

        protected override void Dispose()
        {
            _sharedDataStore.StoreLive -= OnStoreLive;
            _sharedDataStore.SurfaceStatusUpdated -= OnSurfaceStatusUpdated;
            _sharedDataStore.OnBioDataUpdated -= OnBioDataUpdated;
            _sharedDataStore.RadarVehiclePinUpdated.Unsubscribe(OnRadarVehilceUpdated);
            //Exploration.CurrentSystemChanged -= OnCurrentSystemChanged;
            settings.ExplorationViewSettings.DistanceUnitChanged.Unsubscribe(OnDistanceUnitChanged);
            settings.ExplorationViewSettings.RadarDegreesChanged.Unsubscribe(OnDegreesChanged);
            //_explorationLease.Dispose();
            base.Dispose();
        }
    }
}