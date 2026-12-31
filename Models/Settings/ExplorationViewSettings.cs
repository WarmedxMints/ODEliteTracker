using EliteJournalReader;
using Newtonsoft.Json;
using ODMVVM.Events;
using System.ComponentModel;
using System.Windows;

namespace ODEliteTracker.Models.Settings
{
    public sealed class ExplorationViewSettings
    {
        public ExplorationViewSettings()
        {
            worthMappindDetailsChangedTimer = new Timer(FireWorthMapping, null, Timeout.Infinite, Timeout.Infinite);
        }

        private void FireWorthMapping(object? state)
        {
            WorthMappingDetailsChanged.Invoke(this, System.EventArgs.Empty);
            worthMappindDetailsChangedTimer.Change(Timeout.Infinite, Timeout.Infinite);
        }

        private readonly Timer worthMappindDetailsChangedTimer;

        [JsonIgnore]
        public ODEventHandler<int> ViewChanged = new();
        [JsonIgnore]
        public ODEventHandler WorthMappingDetailsChanged = new();
        /* ViewModes
         * Single,
         * HorizontalSplit,
         * VerticalSplit,
         * ThreeWayHorizontalVertical,
         * ThreeWayVerticalHorizontal,
         * Fourway,
         * ThreeWayHorizontal,
         * FourWayHorizontal
         */
        public ExplorationViewMode ViewMode { get; set; } = ExplorationViewMode.Fourway;
        public GridSize GridSize { get; set; } = new()
        {
            GridLengths =
            [
                //HorizontalSplit top - 0
                new(1, GridUnitType.Star),
                 //HorizontalSplit bottom - 1
                new(1, GridUnitType.Star),
                 //VerticalSplit left - 2
                new(1, GridUnitType.Star),
                 //VerticalSplit right - 3
                new(1, GridUnitType.Star),
                //ThreeWayHorizontalVertical Horizontal Top - 4
                new(1, GridUnitType.Star),
                //ThreeWayHorizontalVertical Horizontal Bottom - 5
                new(1, GridUnitType.Star),
                //ThreeWayHorizontalVertical Vertical Left - 6
                new(0.75, GridUnitType.Star),
                //ThreeWayHorizontalVertical Vertical Right - 7
                new(0.25, GridUnitType.Star),
                //ThreeWayVerticalHorizontal Horizontal Top - 8
                new(1, GridUnitType.Star),
                //ThreeWayVerticalHorizontal Horizontal Bottom - 9
                new(1, GridUnitType.Star),
                //ThreeWayVerticalHorizontal Vertical Left - 10
                new(0.25, GridUnitType.Star),
                //ThreeWayVerticalHorizontal Vertical Right - 11
                new(0.75, GridUnitType.Star),
                //Fourway Left - 12
                new(1, GridUnitType.Star),
                //Fourway Right - 13
                new(600, GridUnitType.Pixel),
                //Fourway Left top - 14
                new(1, GridUnitType.Star),
                //Fourway Left bottom - 15
                new(1, GridUnitType.Star),
                //Fourway Right top - 16
                new(180, GridUnitType.Pixel),
                //Fourway Right bottom - 17
                new(1, GridUnitType.Star),
            ]
        };
        /// <summary>On its own as the list above was already saved without these</summary>
        public GridSize HorizontalGridSize { get; set; } = new()
        {
            GridLengths =
            [
                //ThreeWayHorizontal top to bottom - 0 to 2
                new(1.5, GridUnitType.Star),
                new(1, GridUnitType.Star),
                new(1, GridUnitType.Star),
                //FourWayHorizontal top to bottom - 3 to 6
                new(1.5, GridUnitType.Star),
                new(1, GridUnitType.Star),
                new(180, GridUnitType.Pixel),
                new(1, GridUnitType.Star),
            ]
        };
        public GridSize CartoDataGridSize { get; set; } = new()
        {
            GridLengths =
            [
                //Unsold Carto Left - 0
                new(500, GridUnitType.Pixel),
                //Unsold Carto Right - 1
                new(1, GridUnitType.Star),
                //Sold Carto Left - 2
                new(500, GridUnitType.Pixel),
                //Sold Carto Right - 3
                new(1, GridUnitType.Star),
                //Lost Carto Left - 4
                new(500, GridUnitType.Pixel),
                //Lost Carto Right - 5
                new(1, GridUnitType.Star),
           ]
        };
        public Dictionary<ExplorationViewMode, List<ExplorationControl>> ViewControls { get; set; } = new Dictionary<ExplorationViewMode, List<ExplorationControl>>
        { 
            //Deafult Views
            { ExplorationViewMode.Single, [ExplorationControl.CurrentSystem, ExplorationControl.None, ExplorationControl.None, ExplorationControl.None] },
            { ExplorationViewMode.HorizontalSplit, [ExplorationControl.CurrentSystem, ExplorationControl.Route, ExplorationControl.None, ExplorationControl.None] },
            { ExplorationViewMode.VerticalSplit, [ExplorationControl.CurrentSystem, ExplorationControl.Route, ExplorationControl.None, ExplorationControl.None] },
            { ExplorationViewMode.ThreeWayHorizontalVertical, [ExplorationControl.CurrentSystem, ExplorationControl.Route, ExplorationControl.BodyInfo, ExplorationControl.None] },
            { ExplorationViewMode.ThreeWayVerticalHorizontal, [ExplorationControl.CurrentSystem, ExplorationControl.Route, ExplorationControl.BodyInfo, ExplorationControl.None] },
            { ExplorationViewMode.Fourway, [ExplorationControl.CurrentSystem, ExplorationControl.ExoView, ExplorationControl.MiniBodyInfo, ExplorationControl.RouteMinimal] },
            { ExplorationViewMode.ThreeWayHorizontal, DefaultControls(ExplorationViewMode.ThreeWayHorizontal) },
            { ExplorationViewMode.FourWayHorizontal, DefaultControls(ExplorationViewMode.FourWayHorizontal) },
        };

        /// <summary>For the views that aren't in settings saved before they were added</summary>
        private static List<ExplorationControl> DefaultControls(ExplorationViewMode mode) => mode switch
        {
            ExplorationViewMode.ThreeWayHorizontal => [ExplorationControl.CurrentSystem, ExplorationControl.ExoView, ExplorationControl.Route, ExplorationControl.None],
            ExplorationViewMode.FourWayHorizontal => [ExplorationControl.CurrentSystem, ExplorationControl.ExoView, ExplorationControl.MiniBodyInfo, ExplorationControl.RouteMinimal],
            _ => [ExplorationControl.None, ExplorationControl.None, ExplorationControl.None, ExplorationControl.None],
        };
        public Temperature TemperatureDisplay { get; set; } = Temperature.Kelvin;
        public Pressure PressureUnit { get; set; } = Pressure.Pascal;
        [JsonIgnore]
        public ODEventHandler<Distance> DistanceUnitChanged = new();

        private Distance _distanceUnit = Distance.Kilometres;
        public Distance DistanceUnit
        {
            get => _distanceUnit;
            set
            {
                if (_distanceUnit == value) return;
                _distanceUnit = value;
                DistanceUnitChanged.Invoke(this, value);
            }
        }
        [JsonIgnore]
        public ODEventHandler<bool> RadarDegreesChanged = new();

        private bool radarDegrees;
        /// <summary>For the bio and Rhino radars to have 0, 90, 180 and 270 around them, like the game's compass, and not N, E, S and W.</summary>
        public bool RadarDegrees
        {
            get => radarDegrees;
            set
            {
                if (radarDegrees == value)
                    return;
                radarDegrees = value;
                RadarDegreesChanged.Invoke(this, value);
            }
        }
        private ulong worthMapppingValue = 500_000;
        public ulong WorthMappingValue
        {
            get => worthMapppingValue;
            set
            {
                worthMapppingValue = value;
                worthMappindDetailsChangedTimer.Change(1000, Timeout.Infinite);
            }
        }
        private ulong worthMappingDistance = 0;
        public ulong WorthMappingDistance
        {
            get => worthMappingDistance;
            set
            {
                worthMappingDistance = value;
                worthMappindDetailsChangedTimer.Change(1000, Timeout.Infinite);
            }
        }
        public BodyInfoDisplay BodyDisplayOptions { get; set; } = BodyInfoDisplay.All & ~BodyInfoDisplay.BodyId;
        public BodySortCategory BodySortingOptions { get; set; } = BodySortCategory.WorthMappingBodyID;
        public ListSortDirection SortDirection { get; set; } = ListSortDirection.Descending;
        public ExplorationSelectedTab SelectedTab { get; set; } = ExplorationSelectedTab.Exploration;
        public bool ExcludeStarsFromSorting { get; set; } = true;
        public bool ExcludeNonBodies { get; set; } = true;
        public BodyFilterOptions BodyFilters { get; set; } = BodyFilterOptions.NonBodies;
        public NotableBodyNotificationOptions BodyNotificationOptions { get; set; } = new();
        public DateTime IgnoredCartoDate { get; set; } = DateTime.MinValue;
        public bool ShowBodyColumnHeaders { get; set; }
        public GalacticRegions ExoCheckListRegion { get; set; } = GalacticRegions.Unknown;
        public ExplorationStatisticsSettings Statistics { get; set; } = new();
        public int CartoDataSelectedTab { get; set; }
        public int ExoDtaSelectedTab { get; set; }
        public ExplorationControl GetControlView(int index)
        {
            if (ViewControls.TryGetValue(ViewMode, out var control))
            {
                return control[index];
            }

            if (ViewControls.TryAdd(ViewMode, DefaultControls(ViewMode)))
            {
                return ViewControls[ViewMode][index];
            }

            return ExplorationControl.None;
        }

        public void SetView(ExplorationControl control, int index)
        {
            if (ViewControls.TryGetValue(ViewMode, out var controls))
            {
                controls[index] = control;
                return;
            }

            List<ExplorationControl> newControls = [ExplorationControl.None, ExplorationControl.None, ExplorationControl.None, ExplorationControl.None];

            newControls[index] = control;

            ViewControls.TryAdd(ViewMode, newControls);
        }

        internal bool CanSelectView(ExplorationControl control, int index)
        {
            if (ViewControls.TryGetValue(ViewMode, out var controls))
            {
                return CheckView(control, controls, index);
            }

            List<ExplorationControl> newControls = [ExplorationControl.None, ExplorationControl.None, ExplorationControl.None, ExplorationControl.None];
            newControls[index] = control;

            if (ViewControls.TryAdd(ViewMode, newControls))
            {
                return CheckView(control, newControls, index);
            }

            return false;
        }

        private static bool CheckView(ExplorationControl control, List<ExplorationControl> controls, int index)
        {
            var currentControl = controls[index];

            if (currentControl == control)
                return false;

            if (currentControl == ExplorationControl.CurrentSystem && control == ExplorationControl.TreeView
                || currentControl == ExplorationControl.TreeView && control == ExplorationControl.CurrentSystem)
                return true;

            if (currentControl == ExplorationControl.Route && control == ExplorationControl.RouteMinimal
              || currentControl == ExplorationControl.RouteMinimal && control == ExplorationControl.Route)
                return true;

            if (currentControl != ExplorationControl.CurrentSystem && control == ExplorationControl.CurrentSystem && controls.Contains(ExplorationControl.TreeView)
                || currentControl != ExplorationControl.TreeView && control == ExplorationControl.TreeView && controls.Contains(ExplorationControl.CurrentSystem))
                return false;

            if (currentControl != ExplorationControl.Route && control == ExplorationControl.Route && controls.Contains(ExplorationControl.RouteMinimal)
                || currentControl != ExplorationControl.RouteMinimal && control == ExplorationControl.RouteMinimal && controls.Contains(ExplorationControl.Route))
                return false;

            return true;

        }

        public void ChangeView(ExplorationControl desired, int index)
        {
            if (!ViewControls.TryGetValue(ViewMode, out var controls))
            {
                return;
            }

            var currentControl = controls[index];
            var wantedControl = controls.IndexOf(desired);

            if (wantedControl >= 0)
            {
                controls[wantedControl] = currentControl;
                //return desired;
            }

            controls[index] = desired;
            ViewChanged.Invoke(this, index);
        }
    }
}