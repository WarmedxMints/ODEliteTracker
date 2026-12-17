using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Controls.Exploration;
using ODEliteTracker.Database;
using ODEliteTracker.Extensions;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Bookmarks;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Models.Ship;
using ODEliteTracker.Services;
using ODEliteTracker.Services.GalacticRegion;
using ODEliteTracker.Stores;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Commands;
using ODMVVM.Events;
using ODMVVM.Helpers;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    public sealed class BoxelMapContainer : ODObservableObject, ISharedInstance, IDisposable
    {
        #region Dependencies and State Fields
        private readonly SpanshClient _spanshClient;
        private readonly SharedDataStore _sharedData;
        private readonly NotificationService notificationService;
        private readonly IManageJournalEvents journalManager;
        private readonly SettingsStore settings;
        private readonly Stack<BoxelProgress> _navigationHistory = new();
        private readonly DispatcherTimer _cacheAgeTimer;
        private DateTime? _currentBoxelCachedAtUtc;
        private BoxelMapSettings BoxelSettings => settings.BoxelMapSettings;
        private CancellationTokenSource? _fetchCts;
        private readonly ODEliteTrackerDatabaseProvider databaseProvider;
        private BoxelProgress? _currentBoxel;
        private bool _isLoadingExternal;
        private int _renderRevision;
        private bool _hasLoadedNeighbourSpanshData;
        private List<(ulong Address, string Name, Position Pos)> _cachedVisitedSystems = [];
        #endregion

        #region Initialization and Commands
        public BoxelMapContainer(SpanshClient spanshClient,
                                   SharedDataStore sharedData,
                                   NotificationService notificationService,
                                   IManageJournalEvents journalManager,
                                   IODDatabaseProvider dbProvider,
                                   SettingsStore settings)
        {
            _spanshClient = spanshClient;
            _sharedData = sharedData;
            this.notificationService = notificationService;
            this.journalManager = journalManager;
            this.settings = settings;
            databaseProvider = (ODEliteTrackerDatabaseProvider)dbProvider;
            _sharedData.CurrentSystemChanged.Subscribe(OnCurrentSystemChanged);
            ((JournalManager)journalManager).OnStatusFileUpdate.Subscribe(OnStatusChange);
            CopySystemNameCommand = new ODRelayCommand<string?>(CopySystemName);
            SearchBoxelCommand = new ODRelayCommand(async (_) => await SearchBoxelAsync());
            ReturnToCurrentBoxelCommand = new ODRelayCommand(ReturnToCurrentBoxel);
            EnabledMassCodes = new ObservableCollection<char>(this.settings.BoxelMapSettings.EnabledMassCodes);
            ToggleBookmarkCommand = new ODRelayCommand(async (_) => await ToggleCurrentBoxelBookmarkAsync());
            RemoveBookmarkCommand = new ODRelayCommand<BoxelBookmark>(async bm => await RemoveBookmarkAsync(bm));
            ToggleMassCodeCommand = new ODRelayCommand<string>(ToggleMassCode, (s) =>
            {
                if (CurrentBoxel == null)
                    return false;

                OnPropertyChanged(nameof(EnabledMassCodes));
                return true;
            });
            SelectNeighbourCommand = new ODAsyncRelayCommand<BoxelProgress>(async neighbour => await SelectNeighbourAsync(neighbour));
            NavigateBackCommand = new ODAsyncRelayCommand(NavigateBackAsync, () => CanGoBack);
            ClearSelectedNeighbourCommand = new ODRelayCommand(_ => SelectNeighbour = null, _ => selectedNeighbour != null);
            RefreshSpanshCommand = new ODAsyncRelayCommand(RefreshCurrentBoxelSpanshAsync, () => CurrentBoxel != null && !IsLoadingExternal && _spanshClient != null);
            ClearSpanshCacheCommand = new ODRelayCommand(_ => ClearAllSpanshCache(), _ => !IsLoadingExternal && _sharedData.SpanshBoxelCache.Count > 0);
            HideAllCommand = new ODRelayCommand(_ =>
            {
                foreach (var neighbour in NeighbourBoxels)
                {
                    if (neighbour.IsSelected)
                        continue;
                    if (OnlyShowContainedNeighbourBoxels && CurrentBoxel is { } current
                        && !IsBoxelContainedWithin(neighbour, current))
                        continue;

                    neighbour.IsHidden = true;
                }
            });
            ShowAllCommand = new ODRelayCommand(_ =>
            {
                foreach (var neighbour in NeighbourBoxels)
                {
                    neighbour.IsHidden = false;
                }
            });
            SelectRegionCommand = new ODRelayCommand<GalacticRegions>(region =>
            {
                ActiveRegions = [region];
                RegionZoomMode = RegionMapZoomMode.Region;
            });
            SetRegionZoomCommand = new ODRelayCommand<RegionMapZoomMode>(mode =>
            {
                // Restore the current boxel's actual region when switching back from a clicked region
                if (CurrentBoxel is { } boxel)
                    UpdateActiveRegionForBoxel(boxel);

                RegionZoomMode = mode;
            });
            this._sharedData.ShipChangedEvent.Subscribe(ShipChanged);
            this._sharedData.ShipCargoUpdatedEvent.Subscribe(ShipCargoUpdated);
            this._sharedData.ShipStatsUpdated.Subscribe(ShipStatsUpdated);
            _sharedData.CurrentRouteChanged.Subscribe(OnCurrentRouteChanged);
            _sharedData.FSDTarget.Subscribe(OnFSDTarget);

            _cacheAgeTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMinutes(1)
            };
            _cacheAgeTimer.Tick += (_, _) => UpdateCacheAgeText(_currentBoxelCachedAtUtc);
            _cacheAgeTimer.Start();

            if (_sharedData.IsLive)
            {
                OnSharedDataLive(null, true);
                return;
            }

            _sharedData.StoreLive.Subscribe(OnSharedDataLive);
        }

        public IReadOnlyDictionary<ulong, DateTime> VisitTimestamps => _sharedData.VisitTimestamps;
        public ICommand CopySystemNameCommand { get; }
        public ICommand SearchBoxelCommand { get; }
        public ICommand ReturnToCurrentBoxelCommand { get; }
        public ICommand ToggleMassCodeCommand { get; }
        public ICommand SelectNeighbourCommand { get; }
        public ODAsyncRelayCommand NavigateBackCommand { get; }
        public ICommand ClearSelectedNeighbourCommand { get; }
        public ICommand HideAllCommand { get; }
        public ICommand ShowAllCommand { get; }
        public ODRelayCommand<GalacticRegions> SelectRegionCommand { get; }
        public ODRelayCommand<RegionMapZoomMode> SetRegionZoomCommand { get; }

        #endregion

        #region Region and Map Display Properties
        private List<GalacticRegions> _activeRegions = [];
        public List<GalacticRegions> ActiveRegions
        {
            get => _activeRegions;
            private set => SetProperty(ref _activeRegions, value);
        }
        public string ActiveRegionText => ActiveRegions.Count > 0
            ? string.Join(", ", ActiveRegions.Select(r => r.GetEnumDescription()))
            : "Unknown Region";
        public RegionMapZoomMode RegionZoomMode
        {
            get => BoxelSettings.RegionZoomMode;
            set
            {
                BoxelSettings.RegionZoomMode = value;
                OnPropertyChanged(nameof(RegionZoomMode));
            }
        }

        public int SelectedTab
        {
            get => BoxelSettings.SelectedTab;
            set
            {
                BoxelSettings.SelectedTab = value;
                OnPropertyChanged(nameof(SelectedTab));
            }
        }
        public bool CanGoBack => _navigationHistory.Count > 0;
        private IReadOnlyList<BoxelStarListItem> _allBoxelStars = [];
        private bool _wasGalaxyMapOpen;
        private string? _lastAutoCopiedName;
        public AutoCopyMode AutoCopyMode
        {
            get => BoxelSettings.AutoCopyMode;
            set
            {
                BoxelSettings.AutoCopyMode = value;
                OnPropertyChanged(nameof(AutoCopyMode));
            }
        }

        public BoxelAutoCopyMode BoxelAutoCopyMode
        {
            get => BoxelSettings.BoxelAutoCopyMode;
            set
            {
                BoxelSettings.BoxelAutoCopyMode = value;
                OnPropertyChanged(nameof(BoxelAutoCopyMode));
            }
        }

        public BoxelStarFilterMode StarFilterMode
        {
            get => BoxelSettings.StarFilterMode;
            set
            {
                BoxelSettings.StarFilterMode = value;
                ApplyStarFilterAndSort();
                OnPropertyChanged(nameof(StarFilterMode));
            }
        }

        public BoxelStarSortMode StarSortMode
        {
            get => BoxelSettings.StarSortMode;
            set
            {
                BoxelSettings.StarSortMode = value;
                ApplyStarFilterAndSort();
                OnPropertyChanged(nameof(StarSortMode));
            }
        }

        public BoxelHeatmapMode HeatmapMode
        {
            get => BoxelSettings.HeatmapMode;
            set
            {
                BoxelSettings.HeatmapMode = value;
                OnPropertyChanged(nameof(HeatmapMode));
                OnPropertyChanged(nameof(IsHeatmapActive));
                OnPropertyChanged(nameof(HeatmapLegendTitle));
                OnPropertyChanged(nameof(HeatmapMinLabel));
                OnPropertyChanged(nameof(HeatmapMaxLabel));
                OnPropertyChanged(nameof(HeatmapLowColor));
                OnPropertyChanged(nameof(HeatmapMidColor));
                OnPropertyChanged(nameof(HeatmapHighColor));
            }
        }

        public bool IsHeatmapActive => HeatmapMode != BoxelHeatmapMode.None;

        public string HeatmapLegendTitle => HeatmapMode switch
        {
            BoxelHeatmapMode.StarDensity => "Star Density",
            BoxelHeatmapMode.SurveyCompletion => "Survey Completion",
            BoxelHeatmapMode.UnvisitedYield => "Unvisited Yield",
            _ => string.Empty
        };

        public string HeatmapMinLabel => HeatmapMode switch
        {
            BoxelHeatmapMode.SurveyCompletion => "0%",
            BoxelHeatmapMode.UnvisitedYield => "0",
            _ => "Low"
        };

        public string HeatmapMaxLabel => HeatmapMode switch
        {
            BoxelHeatmapMode.SurveyCompletion => "100%",
            BoxelHeatmapMode.UnvisitedYield => "Max",
            _ => "High"
        };

        public Color HeatmapLowColor => HeatmapMode == BoxelHeatmapMode.SurveyCompletion
            ? Color.FromRgb(45, 110, 190)
            : Color.FromRgb(30, 130, 165);

        public Color HeatmapMidColor => HeatmapMode == BoxelHeatmapMode.SurveyCompletion
            ? Color.FromRgb(235, 175, 45)
            : Color.FromRgb(240, 190, 45);

        public Color HeatmapHighColor => HeatmapMode == BoxelHeatmapMode.SurveyCompletion
            ? Color.FromRgb(45, 195, 110)
            : Color.FromRgb(235, 70, 50);

        private string _searchQuery = string.Empty;
        public string SearchQuery
        {
            get => _searchQuery;
            set => SetProperty(ref _searchQuery, value);
        }

        private bool _isInspectingRemoteBoxel;
        public bool IsInspectingRemoteBoxel
        {
            get => _isInspectingRemoteBoxel;
            private set => SetProperty(ref _isInspectingRemoteBoxel, value);
        }

        public bool IsOptionsPanelOpen
        {
            get => BoxelSettings.IsOptionsPanelOpen;
            set
            {
                BoxelSettings.IsOptionsPanelOpen = value;
                OnPropertyChanged(nameof(IsOptionsPanelOpen));
            }
        }

        public bool IsRightPanelOpen
        {
            get => BoxelSettings.IsRightPanelOpen;
            set
            {
                BoxelSettings.IsRightPanelOpen = value;
                OnPropertyChanged(nameof(IsRightPanelOpen));
            }
        }

        public bool ShowRouteLines
        {
            get => BoxelSettings.ShowRouteLines;
            set
            {
                BoxelSettings.ShowRouteLines = value;
                OnPropertyChanged(nameof(ShowRouteLines));
            }
        }

        public bool ShowVisitedStars
        {
            get => BoxelSettings.ShowVisitedStars;
            set
            {
                BoxelSettings.ShowVisitedStars = value;
                OnPropertyChanged(nameof(ShowVisitedStars));
            }
        }

        public bool ShowUnvisitedStars
        {
            get => BoxelSettings.ShowUnvisitedStars;
            set
            {
                BoxelSettings.ShowUnvisitedStars = value;
                OnPropertyChanged(nameof(ShowUnvisitedStars));
            }
        }

        public bool ShowStarLabels
        {
            get => BoxelSettings.ShowStarLabels;
            set
            {
                BoxelSettings.ShowStarLabels = value;
                OnPropertyChanged(nameof(ShowStarLabels));
            }
        }

        public bool ShowGridLines
        {
            get => BoxelSettings.ShowGridLines;
            set
            {
                BoxelSettings.ShowGridLines = value;
                OnPropertyChanged(nameof(ShowGridLines));
            }
        }

        public bool ThreeDMap
        {
            get => BoxelSettings.ThreeDMap;
            set
            {
                BoxelSettings.ThreeDMap = value;
                OnPropertyChanged(nameof(ThreeDMap));
                OnPropertyChanged(nameof(HudText));
            }
        }

        public bool ShowJumpRange
        {
            get => BoxelSettings.ShowJumpRange;
            set
            {
                BoxelSettings.ShowJumpRange = value;
                OnPropertyChanged(nameof(ShowJumpRange));
                OnPropertyChanged(nameof(JumpRange));
            }
        }

        public bool UseCustomJumpRange
        {
            get => BoxelSettings.UseCustomJumpRange;
            set
            {
                BoxelSettings.UseCustomJumpRange = value;
                OnPropertyChanged(nameof(UseCustomJumpRange));
                OnPropertyChanged(nameof(JumpRange));
            }
        }

        public double FixedJumpRange
        {
            get => BoxelSettings.CustomJumpRange;
            set
            {
                BoxelSettings.CustomJumpRange = value;
                OnPropertyChanged(nameof(FixedJumpRange));
                if (UseCustomJumpRange)
                    OnPropertyChanged(nameof(JumpRange));
            }
        }
        private double jumpRange;
        public double JumpRange
        {
            get => UseCustomJumpRange ? BoxelSettings.CustomJumpRange : jumpRange;
            set
            {
                jumpRange = value;
                if (!UseCustomJumpRange)
                    OnPropertyChanged(nameof(JumpRange));
            }
        }
        #endregion

        #region Neighbour Boxel Selection and Filtering
        private List<BoxelProgress> _neighbourBoxels = [];
        public List<BoxelProgress> NeighbourBoxels
        {
            get => _neighbourBoxels;
            private set
            {
                if (!SetProperty(ref _neighbourBoxels, value))
                    return;

                NeighbourBoxelsView = new()
                {
                    Source = _neighbourBoxels,
                    IsLiveFilteringRequested = true
                };
                NeighbourBoxelsView.LiveFilteringProperties.Add(nameof(BoxelProgress.MassCode));
                NeighbourBoxelsView.Filter += NeighbourBoxelsView_Filter;
                NeighbourBoxelsView.View?.MoveCurrentToPosition(-1);
            }
        }

        private BoxelProgress? selectedNeighbour;
        public BoxelProgress? SelectNeighbour
        {
            get => selectedNeighbour;
            set
            {
                if (selectedNeighbour != null)
                    selectedNeighbour.IsSelected = false;

                selectedNeighbour = value;
                if (selectedNeighbour == null)
                {
                    OnPropertyChanged(nameof(SelectNeighbour));
                    return;
                }
                selectedNeighbour.IsHidden = false;
                selectedNeighbour.IsSelected = true;
                OnPropertyChanged(nameof(SelectNeighbour));
            }
        }
        private void NeighbourBoxelsView_Filter(object sender, FilterEventArgs e)
        {
            e.Accepted = e.Item is BoxelProgress boxel
                && CurrentBoxel is { } current
                && boxel.ShouldRenderAsNeighbour(current, EnabledMassCodes, OnlyShowContainedNeighbourBoxels, ignoreHiddenFlag: true);

            //if (e.Item is not BoxelProgress boxel)
            //{
            //    e.Accepted = false;
            //    return;
            //}

            //if (!EnabledMassCodes.Contains(char.ToUpperInvariant(boxel.MassCode)))
            //{
            //    e.Accepted = false;
            //    return;
            //}

            //if (OnlyShowContainedNeighbourBoxels && CurrentBoxel is { } current
            //    && !IsBoxelContainedWithin(boxel, current))
            //{
            //    e.Accepted = false;
            //    return;
            //}

            //e.Accepted = true;
        }

        private static bool IsBoxelContainedWithin(BoxelProgress neighbour, BoxelProgress container)
        {
            const double epsilon = 0.01;
            return neighbour.MinCorner.X >= container.MinCorner.X - epsilon
                && neighbour.MaxCorner.X <= container.MaxCorner.X + epsilon
                && neighbour.MinCorner.Y >= container.MinCorner.Y - epsilon
                && neighbour.MaxCorner.Y <= container.MaxCorner.Y + epsilon
                && neighbour.MinCorner.Z >= container.MinCorner.Z - epsilon
                && neighbour.MaxCorner.Z <= container.MaxCorner.Z + epsilon;
        }

        private CollectionViewSource? neighbourBoxelsView;
        public CollectionViewSource? NeighbourBoxelsView
        {
            get => neighbourBoxelsView;
            set
            {
                neighbourBoxelsView = value;
                OnPropertyChanged(nameof(NeighbourBoxelsView));
            }
        }

        #endregion

        #region Star List Selection and Display
        private IReadOnlyList<BoxelStarListItem> _boxelStars = [];
        public IReadOnlyList<BoxelStarListItem> BoxelStars
        {
            get => _boxelStars;
            private set => SetProperty(ref _boxelStars, value);
        }

        private ulong? _selectedStarAddress;
        public ulong? SelectedStarAddress
        {
            get => _selectedStarAddress;
            set
            {
                if (!SetProperty(ref _selectedStarAddress, value))
                    return;

                if (value is null)
                {
                    SelectedStar = null;
                    return;
                }

                // If the clicked star is currently filtered out of BoxelStars, switch to All so it can be highlighted
                var match = BoxelStars.FirstOrDefault(s => s.SystemAddress == value.Value);
                if (match is null && _allBoxelStars.Any(s => s.SystemAddress == value.Value))
                {
                    StarFilterMode = BoxelStarFilterMode.All;
                    match = BoxelStars.FirstOrDefault(s => s.SystemAddress == value.Value);
                }

                if (!ReferenceEquals(SelectedStar, match))
                    SelectedStar = match;
            }
        }

        #endregion

        #region Mass Code Overlay and Y Slice Properties
        public bool ShowMassCodeOverlay
        {
            get => _showMassCodeOverlay;
            set => SetProperty(ref _showMassCodeOverlay, value);
        }
        private bool _showMassCodeOverlay;

        public bool ShowNeighbourBoxels
        {
            get => BoxelSettings.ShowNeighbourBoxels;
            set
            {
                if (BoxelSettings.ShowNeighbourBoxels == value) return;
                BoxelSettings.ShowNeighbourBoxels = value;

                if (BoxelSettings.ShowNeighbourBoxels && !_hasLoadedNeighbourSpanshData && CurrentBoxel != null)
                {
                    _ = LoadNeighbourSpanshDataAsync(CurrentBoxel);
                }
                OnPropertyChanged(nameof(ShowNeighbourBoxels));
            }
        }

        public bool OnlyShowContainedNeighbourBoxels
        {
            get => BoxelSettings.OnlyShowContainedNeighbourBoxels;
            set
            {
                if (BoxelSettings.OnlyShowContainedNeighbourBoxels == value)
                    return;

                BoxelSettings.OnlyShowContainedNeighbourBoxels = value;
                OnPropertyChanged(nameof(OnlyShowContainedNeighbourBoxels));
                NeighbourBoxelsView?.View?.Refresh();

                if (value && SelectNeighbour is { } selected && CurrentBoxel is { } current
                    && !IsBoxelContainedWithin(selected, current))
                {
                    SelectNeighbour = null;
                }
            }
        }

        // Valid Elite Dangerous mass codes: 'a' (10 ly) through 'h' (1280 ly)
        public char OverlayMassCode
        {
            get => _overlayMassCode;
            set => SetProperty(ref _overlayMassCode, value);
        }
        private char _overlayMassCode = 'c'; // Default to C-mass (40 ly) or dynamically set to one tier below CurrentBoxel.MassCode

        public IReadOnlyList<char> AvailableMassCodes { get; } = ['a', 'b', 'c', 'd', 'e', 'f', 'g', 'h'];
        public ObservableCollection<char> EnabledMassCodes { get; }

        public bool UseYSlice
        {
            get => BoxelSettings.UseYSlice;
            set
            {
                if (CheckPropertyChenged(BoxelSettings.UseYSlice, value))
                {
                    BoxelSettings.UseYSlice = value;
                    OnPropertyChanged(nameof(UseYSlice));
                }
            }
        }

        private double targetY;
        public double TargetY
        {
            get => targetY;
            set => SetProperty(ref targetY, value);
        }

        private double _maxSliceThicknessLy = 20.0;
        public double MaxSliceThicknessLy
        {
            get => _maxSliceThicknessLy;
            private set => SetProperty(ref _maxSliceThicknessLy, value);
        }

        private double ySliceThicknessLy = 1;
        public double YSliceThicknessLy
        {
            get => ySliceThicknessLy;
            set => SetProperty(ref ySliceThicknessLy, value);
        }

        public double MinSliceY
        {
            get => BoxelSettings.MinSliceY;
            private set
            {
                if (CheckPropertyChenged(BoxelSettings.MinSliceY, value))
                {
                    BoxelSettings.MinSliceY = value;
                    OnPropertyChanged(nameof(MinSliceY));
                }
            }
        }

        public double MaxSliceY
        {
            get => BoxelSettings.MaxSliceY;
            private set
            {
                if (CheckPropertyChenged(BoxelSettings.MaxSliceY, value))
                {
                    BoxelSettings.MaxSliceY = value;
                    OnPropertyChanged(nameof(MaxSliceY));
                }
            }
        }

        #endregion

        #region Current Boxel and Render State
        private BoxelStarListItem? _selectedStar;
        public BoxelStarListItem? SelectedStar
        {
            get => _selectedStar;
            set
            {
                if (SetProperty(ref _selectedStar, value))
                {
                    SelectedStarAddress = value?.IsUndiscoveredGap == true ? null : value?.SystemAddress;
                }
            }
        }

        public BoxelProgress? CurrentBoxel
        {
            get => _currentBoxel;
            private set
            {
                SetProperty(ref _currentBoxel, value);
                if (CurrentBoxel != null)
                {
                    OverlayMassCode = (char)Math.Max('a', CurrentBoxel.MassCode - 1);
                    UpdateActiveRegionForBoxel(CurrentBoxel);
                }
                NeighbourBoxelsView?.View?.Refresh();
                OnPropertyChanged(nameof(HudText));
            }
        }

        public int RenderRevision
        {
            get => _renderRevision;
            private set => SetProperty(ref _renderRevision, value);
        }

        public bool IsLoadingExternal
        {
            get => _isLoadingExternal;
            private set => SetProperty(ref _isLoadingExternal, value);
        }
        private double _scale2D;
        public double Scale2D
        {
            get => _scale2D;
            set
            {
                if (SetProperty(ref _scale2D, value) && !ThreeDMap)
                    OnPropertyChanged(nameof(HudText));
            }
        }

        private double _scale3D;
        public double Scale3D
        {
            get => _scale3D;
            set
            {
                if (SetProperty(ref _scale3D, value) && ThreeDMap)
                    OnPropertyChanged(nameof(HudText));
            }
        }

        public string HudText
        {
            get
            {
                if (CurrentBoxel is not { } b)
                    return string.Empty;

                string sizeMetric = ThreeDMap
                    ? $"VOLUME: {b.VolumeCubicLy:N0} ly³"
                    : $"AREA: {b.FootprintAreaSqLy:N0} ly²";
                double scale = ThreeDMap ? Scale3D : Scale2D;

                return $"BOXEL: {b.DisplayName}  |  MASS: {b.MassCode} ({b.SideLengthLy:N0} ly)  |  {sizeMetric}  |  SURVEY: {b.VisitedStars.Count}/{b.EstimatedTotalSystems} ({b.CompletionRaioString})  |  SCALE: {scale:F2} px/ly";
            }
        }

        private string _cacheAgeText = string.Empty;
        public string CacheAgeText
        {
            get => _cacheAgeText;
            private set => SetProperty(ref _cacheAgeText, value);
        }

        private bool _isCacheStale;
        public bool IsCacheStale
        {
            get => _isCacheStale;
            private set => SetProperty(ref _isCacheStale, value);
        }

        #endregion

        #region Cache Age and Shared Data Lifecycle
        private void UpdateCacheAgeText(DateTime? cachedAtUtc)
        {
            _currentBoxelCachedAtUtc = cachedAtUtc;
            if (cachedAtUtc is not { } timestamp || timestamp == default)
            {
                CacheAgeText = "Boxel Cache Age: Not cached";
                IsCacheStale = false;
                return;
            }
            var age = DateTime.UtcNow - timestamp;
            IsCacheStale = age.TotalDays >= 7;
            CacheAgeText = age.TotalSeconds < 60
                ? "Boxel Cache Age: Just now"
                : age.TotalHours < 1
                    ? $"Boxel Cache Age: {(int)age.TotalMinutes}m ago"
                    : age.TotalDays < 1
                        ? $"Boxel Cache Age: {(int)age.TotalHours}h ago"
                        : $"Boxel Cache Age: {(int)age.TotalDays}d ago";
        }

        public bool SharedIsLive => _sharedData.IsLive;

        public ODEventHandler<bool> SharedInstanceLive => new();

        private async void OnSharedDataLive(object? sender, bool e)
        {
            if (!e)
                return;

            SharedInstanceLive.Invoke(this, true);

            if (_sharedData.SpanshBoxelCache.Count == 0)
                await databaseProvider.RestoreSpanshBoxelCacheAsync(_sharedData.SpanshBoxelCache);

            if (_sharedData.CurrentSystem is { } current)
                _ = UpdateSystemAsync(current);
            ShipChanged(null, _sharedData.CurrentShipInfo);
            await LoadBookmarksAsync();
        }

        private void UpdateActiveRegionForBoxel(BoxelProgress? boxel)
        {
            if (boxel is null)
            {
                if (_activeRegions.Count > 0)
                    ActiveRegions = [];
                OnPropertyChanged(nameof(ActiveRegionText));
                return;
            }

            var region = (GalacticRegions)RegionMap.FindRegion(boxel.Center).Id;
            if (region == GalacticRegions.Unknown)
            {
                if (_activeRegions.Count > 0)
                    ActiveRegions = [];
                OnPropertyChanged(nameof(ActiveRegionText));
                return;
            }

            // Avoid firing PropertyChanged (and re-rasterizing RegionMapDisplay's BitmapCache) if still in the same region
            if (_activeRegions.Count == 1 && _activeRegions[0] == region)
                return;

            ActiveRegions = [region];
            OnPropertyChanged(nameof(ActiveRegionText));
        }

        private void CopySystemName(string? obj)
        {
            notificationService.SetClipboard(obj);
        }

        public void ToggleMassCode(string massCode)
        {
            char code = char.ToUpperInvariant(massCode.First());
            if (!EnabledMassCodes.Remove(code))
                EnabledMassCodes.Add(code);

            NeighbourBoxelsView?.View?.Refresh();
        }
        private void OnCurrentSystemChanged(object? sender, StarSystem? system)
        {
            if (system is null)
                return;

            _lastAutoCopiedName = null;
            if (!IsInspectingRemoteBoxel)
                _ = UpdateSystemAsync(system);
        }

        private void OnCurrentRouteChanged(object? sender, List<StarSystem> route)
        {
            if (route is null || route.Count == 0 || CurrentBoxel is not { } boxel)
                return;

            bool anyAdded = false;

            foreach (var sys in route)
            {
                if (sys.Address == 0)
                    continue;

                ulong sysBoxelId = BoxelTracker.GetBoxelId(sys.Address);
                int systemIndex = BoxelTracker.GetSystemIndex(sys.Address);

                // Cache globally in BoxelTracker so it persists if you switch boxels and come back
                var star = new BoxelStar(sys.Address, sys.Name, systemIndex, sys.Position, IsFromNavRoute: true);
                BoxelTracker.KnownUnvisitedStars.TryAdd(sys.Address, star);

                // Check active boxel
                if (sysBoxelId == boxel.BoxelId &&
                    !boxel.VisitedStars.ContainsKey(sys.Address) &&
                    boxel.KnownUnvisitedStars.TryAdd(sys.Address, star))
                {
                    anyAdded = true;
                }

                // Check currently loaded neighbor boxels
                foreach (var neighbour in NeighbourBoxels)
                {
                    if (sysBoxelId == neighbour.BoxelId &&
                        !neighbour.VisitedStars.ContainsKey(sys.Address) &&
                        neighbour.KnownUnvisitedStars.TryAdd(sys.Address, star))
                    {
                        anyAdded = true;
                    }
                }
            }

            if (anyAdded)
            {
                RefreshBoxelUI(boxel);
            }
        }

        public void ReturnToCurrentBoxel(object? obj)
        {
            IsInspectingRemoteBoxel = false;
            SearchQuery = string.Empty;
            SelectedBookmark = null;
            ClearNavigationHistory();
            if (_sharedData.CurrentSystem is { } current)
                _ = UpdateSystemAsync(current);
        }

        private void OnStatusChange(object? sender, StatusFileEvent? status)
        {
            if (status is null)
                return;

            bool isGalaxyMapOpen = status.GuiFocus == StatusGuiFocus.GalaxyMap;

            if (isGalaxyMapOpen && !_wasGalaxyMapOpen && AutoCopyMode == Models.AutoCopyMode.GalaxyMap)
            {
                TryAutoCopyNextUnvisited();
            }

            _wasGalaxyMapOpen = isGalaxyMapOpen;
        }

        private void TryAutoCopyNextUnvisited()
        {
            if (CurrentBoxel is not { } boxel)
                return;

            switch (BoxelAutoCopyMode)
            {
                case BoxelAutoCopyMode.Unvisited:
                    _ = TryCopyNextUnvisited(boxel);
                    break;
                case BoxelAutoCopyMode.Undiscovered:
                    _ = TryCopyNextUndiscovered(boxel);
                    break;
                default:
                case BoxelAutoCopyMode.Both:
                    if (!TryCopyNextUnvisited(boxel))
                        _ = TryCopyNextUndiscovered(boxel);
                    break;
            }
        }

        private bool TryCopyNextUnvisited(BoxelProgress boxel)
        {
            BoxelStar? current = boxel.VisitedStars.Values.FirstOrDefault(s => s.IsCurrent);
            if (current is null)
                return false;

            BoxelStar? nextKnown = boxel.KnownUnvisitedStars.Values
                                    .OrderBy(s => s.StarPos.DistanceFrom(current.StarPos))
                                    .ThenBy(s => s.SystemIndex)
                                    .FirstOrDefault();

            if (nextKnown is not null)
            {
                if (string.Equals(_lastAutoCopiedName, nextKnown.Name, StringComparison.OrdinalIgnoreCase))
                    return false;

                _lastAutoCopiedName = nextKnown.Name;
                //SelectedStarAddress = nextKnown.SystemAddress;
                CopySystemName(nextKnown.Name);
                return true;
            }
            return false;
        }

        private bool TryCopyNextUndiscovered(BoxelProgress boxel)
        {
            var firstGap = BoxelTracker.GetUndiscoveredGaps(boxel).FirstOrDefault();
            if (string.IsNullOrEmpty(firstGap.Name) ||
                string.Equals(_lastAutoCopiedName, firstGap.Name, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            _lastAutoCopiedName = firstGap.Name;
            //SelectedStarAddress = null; // No coordinates yet for undiscovered systems
            CopySystemName(firstGap.Name);
            return true;
        }

        public async Task SelectNeighbourAsync(BoxelProgress? neighbour)
        {
            if (neighbour is null || neighbour == CurrentBoxel)
                return;

            SelectedBookmark = null;
            if (CurrentBoxel is not null)
            {
                _navigationHistory.Push(CurrentBoxel);
                OnPropertyChanged(nameof(CanGoBack));
            }
            SelectNeighbour = null;
            IsInspectingRemoteBoxel = true;
            await LoadBoxelAsync(neighbour);
        }

        public async Task NavigateBackAsync()
        {
            if (_navigationHistory.Count == 0)
                return;

            SelectedBookmark = null;
            var previousBoxel = _navigationHistory.Pop();
            OnPropertyChanged(nameof(CanGoBack));
            NavigateBackCommand.RaiseCanExecuteChanged();

            if (_navigationHistory.Count == 0 && _sharedData.CurrentSystem is { } current && previousBoxel.Contains(current.Address).contains)
            {
                IsInspectingRemoteBoxel = false;
                await UpdateSystemAsync(current); // Ensures newly visited stars since leaving are marked visited!
                return;
            }
            await LoadBoxelAsync(previousBoxel);
        }

        private void ClearNavigationHistory()
        {
            if (_navigationHistory.Count == 0)
                return;

            _navigationHistory.Clear();
            OnPropertyChanged(nameof(CanGoBack));
        }

        #endregion

        #region Star List Construction and Filtering
        private void RebuildStarList(BoxelProgress boxel)
        {
            BoxelStar? current = boxel.VisitedStars.Values.FirstOrDefault(s => s.IsCurrent);

            var visitedItems = boxel.VisitedStars.Values.Select(s => new BoxelStarListItem(
                s.SystemAddress,
                s.SystemIndex,
                s.Name,
                s.StarPos,
                s.IsCurrent,
                IsVisited: true,
                IsUndiscoveredGap: false,
                DistanceFromCurrentLy: current is not null ? s.StarPos.DistanceFrom(current.StarPos) : 0));

            var unvisitedItems = boxel.KnownUnvisitedStars.Values.Select(s => new BoxelStarListItem(
                s.SystemAddress,
                s.SystemIndex,
                s.Name,
                s.StarPos,
                IsCurrent: false,
                IsVisited: false,
                IsUndiscoveredGap: false,
                IsFromNavRoute: s.IsFromNavRoute,
                DistanceFromCurrentLy: current is not null ? s.StarPos.DistanceFrom(current.StarPos) : 0));

            var gapItems = BoxelTracker.GetUndiscoveredGaps(boxel).Select(g => new BoxelStarListItem(
                SystemAddress: 0,
                SystemIndex: g.Index,
                Name: g.Name,
                StarPos: null,
                IsCurrent: false,
                IsVisited: false,
                IsUndiscoveredGap: true,
                DistanceFromCurrentLy: 0));

            _allBoxelStars = visitedItems
                .Concat(unvisitedItems)
                .Concat(gapItems)
                .ToList();

            ApplyStarFilterAndSort();
        }

        private void ApplyStarFilterAndSort()
        {
            IEnumerable<BoxelStarListItem> query = StarFilterMode switch
            {
                BoxelStarFilterMode.Unvisited => _allBoxelStars.Where(s => !s.IsVisited && !s.IsUndiscoveredGap),
                BoxelStarFilterMode.Visited => _allBoxelStars.Where(s => s.IsVisited),
                BoxelStarFilterMode.Undiscovered => _allBoxelStars.Where(s => s.IsUndiscoveredGap),
                _ => _allBoxelStars.Where(s => !s.IsUndiscoveredGap) // Keep "All" focused on mapped stars
            };

            query = StarSortMode switch
            {
                BoxelStarSortMode.Distance => query.OrderBy(s => s.DistanceFromCurrentLy).ThenBy(s => s.SystemIndex),
                _ => query.OrderBy(s => s.SystemIndex)
            };

            BoxelStars = query.ToList();
        }

        public Task UpdateSystemAsync(StarSystem currentSystem) => LoadBoxelAsync(currentSystem.Address,
                                                                                  currentSystem.Name,
                                                                                  currentSystem.Position,
                                                                                  isPlayerCurrentlyInBoxel: true);

        #endregion

        #region Spansh Data and Cache Management
        public ODAsyncRelayCommand RefreshSpanshCommand { get; }
        public ODRelayCommand ClearSpanshCacheCommand { get; }

        private async Task RefreshCurrentBoxelSpanshAsync()
        {
            if (CurrentBoxel is not { } boxel || IsLoadingExternal || _spanshClient == null)
                return;

            _sharedData.SpanshBoxelCache.Remove(boxel.BoxelId);

            // Clear stale Spansh stars while preserving any active NavRoute discoveries
            foreach (var key in boxel.KnownUnvisitedStars
                .Where(kvp => !kvp.Value.IsFromNavRoute)
                .Select(kvp => kvp.Key)
                .ToList())
            {
                boxel.KnownUnvisitedStars.Remove(key);
            }

            boxel.HighestSystemIndexSeen = Math.Max(
                boxel.VisitedStars.Count > 0 ? boxel.VisitedStars.Values.Max(s => s.SystemIndex) : -1,
                boxel.KnownUnvisitedStars.Count > 0 ? boxel.KnownUnvisitedStars.Values.Max(s => s.SystemIndex) : -1);

            var (paddedMin, paddedMax) = GetPaddedBounds(boxel);
            NeighbourBoxels = await Task.Run(
                () => BuildNeighbourBoxels(boxel, _cachedVisitedSystems, [], paddedMin, paddedMax));
            RefreshBoxelUI(boxel);
            UpdateCacheAgeText(null);

            var ct = ResetFetchToken();
            IsLoadingExternal = true;
            _hasLoadedNeighbourSpanshData = false;

            try
            {
                bool includeNeighbours = ShowNeighbourBoxels;
                var queryMin = includeNeighbours ? paddedMin : boxel.MinCorner;
                var queryMax = includeNeighbours ? paddedMax : boxel.MaxCorner;

                var results = await _spanshClient.GetSystemsInBoxelAsync(queryMin, queryMax, ct);
                ct.ThrowIfCancellationRequested();

                DateTime nowUtc = DateTime.UtcNow;
                _sharedData.SpanshBoxelCache.Set(boxel.BoxelId, results, includeNeighbours, nowUtc);

                await ApplySpanshDataToBoxelAsync(boxel, results, includeNeighbours, paddedMin, paddedMax, ct);

                // Needs NeighbourBoxels, so it runs after the apply step
                if (includeNeighbours)
                    SeedNeighbourCache(boxel, results, paddedMin, paddedMax, nowUtc);
                UpdateCacheAgeText(nowUtc);
            }
            catch (OperationCanceledException)
            {
                // Superseded by a newer request
            }
            catch
            {
                // Keep visited stars and local neighbours if Spansh fails
            }
            finally
            {
                if (!ct.IsCancellationRequested)
                {
                    IsLoadingExternal = false;
                }
                RefreshSpanshCommand.RaiseCanExecuteChanged();
            }
        }

        private void ClearAllSpanshCache()
        {
            if (IsLoadingExternal)
                return;

            _fetchCts?.Cancel();
            _sharedData.SpanshBoxelCache.Clear();
            _hasLoadedNeighbourSpanshData = false;

            if (CurrentBoxel is { } boxel)
            {
                boxel.KnownUnvisitedStars.Clear();
                boxel.HighestSystemIndexSeen = boxel.VisitedStars.Count > 0
                    ? boxel.VisitedStars.Values.Max(s => s.SystemIndex)
                    : -1;

                var (paddedMin, paddedMax) = GetPaddedBounds(boxel);
                NeighbourBoxels = BuildNeighbourBoxels(boxel, _cachedVisitedSystems, [], paddedMin, paddedMax);
                RefreshBoxelUI(boxel);
            }

            ClearSpanshCacheCommand.RaiseCanExecuteChanged();
        }

        private async Task LoadBoxelAsync(BoxelProgress boxel)
        {
            var ct = ResetFetchToken();
            _hasLoadedNeighbourSpanshData = false;

            try
            {
                await LoadBoxelActual(boxel, ct);
            }
            catch (OperationCanceledException)
            {
                // Superseded
            }
        }

        private async Task LoadBoxelAsync(ulong systemAddress, string systemName, Position starPos, bool isPlayerCurrentlyInBoxel = true)
        {
            var ct = ResetFetchToken();
            _hasLoadedNeighbourSpanshData = false;

            try
            {
                var (visited, boxel) = await Task.Run(() =>
                {
                    var v = _sharedData.Systems.Values
                        .Where(s => s.Position != null)
                        .Select(s => (s.Address, s.Name, s.Position!))
                        .ToList();

                    var b = BoxelTracker.BuildSingleBoxel(systemAddress, systemName, starPos, v, isPlayerCurrentlyInBoxel);
                    return (v, b);
                }, ct);

                ct.ThrowIfCancellationRequested();
                _cachedVisitedSystems = visited;

                await LoadBoxelActual(boxel, ct);
            }
            catch (OperationCanceledException)
            {
                // Superseded
            }
        }

        private async Task<bool> LoadBoxelActual(BoxelProgress boxel, CancellationToken ct)
        {
            _hasLoadedNeighbourSpanshData = false;
            var (paddedMin, paddedMax) = GetPaddedBounds(boxel);

            bool hasCacheHit = _sharedData.SpanshBoxelCache.TryGet(
                boxel.BoxelId,
                out var cachedResults,
                out var cachedIncludesNeighbours,
                out var cachedAtUtc);

            if (hasCacheHit)
            {
                var neighbours = await Task.Run(() =>
                {
                    var spanshAll = cachedResults
                        .Select(r => ((ulong)r.Id64, r.Name, new Position(r.X, r.Y, r.Z)))
                        .ToList();

                    BoxelTracker.MergeExternalSystems(boxel, spanshAll);
                    return BuildNeighbourBoxels(boxel, _cachedVisitedSystems, spanshAll, paddedMin, paddedMax);
                }, ct);

                ct.ThrowIfCancellationRequested();
                _hasLoadedNeighbourSpanshData = cachedIncludesNeighbours;

                ApplyBoxelToUI(boxel, neighbours);
                UpdateCacheAgeText(cachedAtUtc);

                if (!ShowNeighbourBoxels || cachedIncludesNeighbours)
                    return false;
            }
            else
            {
                // Complete cache miss: show local visited stars immediately
                var initialNeighbours = await Task.Run(
                    () => BuildNeighbourBoxels(boxel, _cachedVisitedSystems, [], paddedMin, paddedMax), ct);

                ct.ThrowIfCancellationRequested();
                ApplyBoxelToUI(boxel, initialNeighbours);
                UpdateCacheAgeText(null);
            }

            try
            {
                IsLoadingExternal = true;
                bool includeNeighbours = ShowNeighbourBoxels;
                var queryMin = includeNeighbours ? paddedMin : boxel.MinCorner;
                var queryMax = includeNeighbours ? paddedMax : boxel.MaxCorner;

                var results = await _spanshClient.GetSystemsInBoxelAsync(queryMin, queryMax, ct);
                ct.ThrowIfCancellationRequested();

                DateTime nowUtc = DateTime.UtcNow;
                _sharedData.SpanshBoxelCache.Set(boxel.BoxelId, results, includeNeighbours, nowUtc);

                // Seed all neighbor boxels from this padded query so clicking them is instant
                await ApplySpanshDataToBoxelAsync(boxel, results, includeNeighbours, paddedMin, paddedMax, ct);

                // Needs NeighbourBoxels, so it runs after the apply step
                if (includeNeighbours)
                    SeedNeighbourCache(boxel, results, paddedMin, paddedMax, nowUtc);
                UpdateCacheAgeText(nowUtc);
            }
            catch (OperationCanceledException)
            {
                // Superseded
            }
            catch
            {
                // Keep local/cached stars
            }
            finally
            {
                if (!ct.IsCancellationRequested)
                {
                    IsLoadingExternal = false;
                }
            }
            return true;
        }

        private void ApplyBoxelToUI(BoxelProgress boxel, List<BoxelProgress> neighbours)
        {
            MinSliceY = boxel.MinCorner.Y;
            MaxSliceY = boxel.MaxCorner.Y;
            TargetY = boxel.Center.Y;
            MaxSliceThicknessLy = Math.Max(boxel.SideLengthLy * 0.5, 5.0);
            YSliceThicknessLy = Math.Clamp(boxel.SideLengthLy * 0.15, 1.0, MaxSliceThicknessLy);

            NeighbourBoxels = neighbours;
            CurrentBoxel = boxel;
            RebuildStarList(boxel);
            UpdateBookmarkState();
            RenderRevision++;

            if (AutoCopyMode == AutoCopyMode.Arrive && !IsInspectingRemoteBoxel)
            {
                TryAutoCopyNextUnvisited();
            }
        }

        private async Task LoadNeighbourSpanshDataAsync(BoxelProgress boxel)
        {
            var (paddedMin, paddedMax) = GetPaddedBounds(boxel);

            // Check cache first in case we already fetched neighbours for this boxel earlier in the session
            if (_sharedData.SpanshBoxelCache.TryGet(boxel.BoxelId, out var cachedResults, out var cachedIncludesNeighbours, out var cachedAtUtc) &&
                    cachedIncludesNeighbours)
            {
                ApplySpanshDataToBoxel(boxel, cachedResults, includesNeighbours: true, paddedMin, paddedMax);
                return;
            }

            if (_spanshClient == null) return;

            var ct = ResetFetchToken();
            IsLoadingExternal = true;

            try
            {
                var results = await _spanshClient.GetSystemsInBoxelAsync(paddedMin, paddedMax, ct);
                ct.ThrowIfCancellationRequested();

                DateTime nowUtc = DateTime.UtcNow;
                _sharedData.SpanshBoxelCache.Set(boxel.BoxelId, results, includesNeighbours: true, nowUtc);
                ApplySpanshDataToBoxel(boxel, results, includesNeighbours: true, paddedMin, paddedMax);
                SeedNeighbourCache(boxel, results, paddedMin, paddedMax, nowUtc);
                UpdateCacheAgeText(nowUtc);
            }
            catch (OperationCanceledException)
            {
                // Superseded by a newer request
            }
            catch
            {
                // Keep existing local visited neighbours if Spansh fails
            }
            finally
            {
                if (!ct.IsCancellationRequested)
                {
                    IsLoadingExternal = false;
                }
            }
        }

        private void ApplySpanshDataToBoxel(BoxelProgress boxel, List<SpanshSystemSearchResult> results, bool includesNeighbours, Position paddedMin, Position paddedMax)
        {
            var spanshAll = results
                .Select(r => ((ulong)r.Id64, r.Name, new Position(r.X, r.Y, r.Z)))
                .ToList();

            BoxelTracker.MergeExternalSystems(boxel, spanshAll);

            if (includesNeighbours)
            {
                NeighbourBoxels = BuildNeighbourBoxels(boxel, _cachedVisitedSystems, spanshAll, paddedMin, paddedMax);
                _hasLoadedNeighbourSpanshData = true;
            }

            RefreshBoxelUI(boxel);
        }

        private async Task ApplySpanshDataToBoxelAsync(BoxelProgress boxel,
                                                       IEnumerable<SpanshSystemSearchResult> results,
                                                       bool includesNeighbours,
                                                       Position paddedMin,
                                                       Position paddedMax,
                                                       CancellationToken ct = default)
        {
            var visitedSnapshot = _cachedVisitedSystems;

            var neighbours = await Task.Run(() =>
            {
                var spanshAll = results
                    .Select(r => ((ulong)r.Id64, r.Name, new Position(r.X, r.Y, r.Z)))
                    .ToList();

                BoxelTracker.MergeExternalSystems(boxel, spanshAll);
                return includesNeighbours
                    ? BuildNeighbourBoxels(boxel, visitedSnapshot, spanshAll, paddedMin, paddedMax)
                    : BuildNeighbourBoxels(boxel, visitedSnapshot, [], paddedMin, paddedMax);
            }, ct);

            ct.ThrowIfCancellationRequested();
            _hasLoadedNeighbourSpanshData = includesNeighbours;

            // Update NeighbourBoxels first, then refresh CurrentBoxel and star list once
            NeighbourBoxels = neighbours;
            RefreshBoxelUI(boxel);
        }

        private void RefreshBoxelUI(BoxelProgress boxel)
        {
            if (!ReferenceEquals(CurrentBoxel, boxel))
            {
                CurrentBoxel = boxel;
            }
            else
            {
                OnPropertyChanged(nameof(CurrentBoxel));
            }

            RebuildStarList(boxel);
            UpdateBookmarkState();
            RenderRevision++;

            if (AutoCopyMode == AutoCopyMode.Arrive && !IsInspectingRemoteBoxel)
            {
                TryAutoCopyNextUnvisited();
            }
        }

        /// <summary>
        /// Seeds the cache with neighbour boxels from a padded query so clicking them is instant. Only boxels that lie fully
        /// inside the padded bounds are stored: a boxel that sticks out of the query area would otherwise be cached with
        /// only part of its stars and then treated as complete. Call after NeighbourBoxels has been rebuilt.
        /// </summary>
        private void SeedNeighbourCache(BoxelProgress boxel,
                                        List<SpanshSystemSearchResult> results,
                                        Position paddedMin,
                                        Position paddedMax,
                                        DateTime nowUtc)
        {
            const double eps = 0.01;
            var cache = _sharedData.SpanshBoxelCache;

            var fullyCovered = new HashSet<ulong>();
            foreach (var n in NeighbourBoxels)
            {
                if (n.MinCorner.X >= paddedMin.X - eps && n.MaxCorner.X <= paddedMax.X + eps &&
                    n.MinCorner.Y >= paddedMin.Y - eps && n.MaxCorner.Y <= paddedMax.Y + eps &&
                    n.MinCorner.Z >= paddedMin.Z - eps && n.MaxCorner.Z <= paddedMax.Z + eps)
                {
                    fullyCovered.Add(n.BoxelId);
                }
            }

            foreach (var group in results.GroupBy(r => BoxelTracker.GetBoxelId(r.Id64)))
            {
                if (group.Key == boxel.BoxelId || !fullyCovered.Contains(group.Key))
                    continue; // partial boxels are not cached, so opening one fetches its full data

                if (!cache.TryGet(group.Key, out _, out _, out _))
                    cache.Set(group.Key, [.. group], includesNeighbours: false, nowUtc);
            }

            // Mark the boxel being viewed as most recently used so seeding never pushes it out first
            cache.TryGet(boxel.BoxelId, out _, out _, out _);
        }

        private static (Position Min, Position Max) GetPaddedBounds(BoxelProgress boxel)
        {
            double pad = Math.Clamp(boxel.SideLengthLy * 0.5, 30.0, 120.0);
            return (
                new Position(boxel.MinCorner.X - pad, boxel.MinCorner.Y - pad, boxel.MinCorner.Z - pad),
                new Position(boxel.MaxCorner.X + pad, boxel.MaxCorner.Y + pad, boxel.MaxCorner.Z + pad)
            );
        }

        private static List<BoxelProgress> BuildNeighbourBoxels(BoxelProgress activeBoxel,
                                                                        IEnumerable<(ulong Address, string Name, Position Position)> visitedSystems,
                                                                        IEnumerable<(ulong Address, string Name, Position Position)> spanshSystems,
                                                                        Position searchMin,
                                                                        Position searchMax)
        {
            var visitedList = visitedSystems.ToList();
            var spanshList = spanshSystems.ToList();

            static bool InBounds(Position p, Position min, Position max) =>
                p.X >= min.X && p.X <= max.X &&
                p.Y >= min.Y && p.Y <= max.Y &&
                p.Z >= min.Z && p.Z <= max.Z;

            // Combine visited + Spansh candidates inside the expanded search bounds
            var allCandidates = visitedList
                .Where(s => InBounds(s.Position, searchMin, searchMax))
                .Concat(spanshList.Where(s => InBounds(s.Position, searchMin, searchMax)))
                .GroupBy(s => s.Address)
                .Select(g => g.First());

            var neighbourGroups = allCandidates
                .GroupBy(s => BoxelTracker.GetBoxelId(s.Address))
                .Where(g => g.Key != activeBoxel.BoxelId);

            var neighbours = new List<BoxelProgress>();
            foreach (var group in neighbourGroups)
            {
                var seed = group.First();
                var neighbourBoxel = BoxelTracker.BuildSingleBoxel(
                    seed.Address,
                    seed.Name,
                    seed.Position,
                    visitedList,
                    isPlayerCurrentlyInBoxel: false);

                // Attach any Spansh systems belonging to this neighbour boxel
                var neighbourSpansh = group.Where(s => !neighbourBoxel.VisitedStars.ContainsKey(s.Address));
                BoxelTracker.MergeExternalSystems(neighbourBoxel, neighbourSpansh);
                neighbours.Add(neighbourBoxel);
            }

            return neighbours;
        }

        #endregion

        #region Boxel Search and External Results
        public async Task SearchBoxelAsync()
        {
            if (string.IsNullOrWhiteSpace(SearchQuery))
                return;

            SelectedBookmark = null;
            // Check local visited systems first
            var localMatch = _sharedData.Systems.Values
                .FirstOrDefault(s => s.Name.StartsWith(SearchQuery.Trim(), StringComparison.OrdinalIgnoreCase));

            ulong seedAddress;
            string seedName;
            Position seedPos;

            if (localMatch is not null)
            {
                seedAddress = localMatch.Address;
                seedName = localMatch.Name;
                seedPos = localMatch.Position;
            }
            else
            {
                var ct = ResetFetchToken();
                var remoteMatch = await _spanshClient.FindSystemByNameOrPrefixAsync(SearchQuery, ct);
                if (remoteMatch is null)
                    return;

                seedAddress = remoteMatch.Id64;
                seedName = remoteMatch.Name;
                seedPos = new Position(remoteMatch.X, remoteMatch.Y, remoteMatch.Z);
            }

            bool isCurrentBoxel = _sharedData.CurrentSystem is { } cur &&
                                  BoxelTracker.GetBoxelId(cur.Address) == BoxelTracker.GetBoxelId(seedAddress);

            IsInspectingRemoteBoxel = !isCurrentBoxel;
            ClearNavigationHistory();
            await LoadBoxelAsync(seedAddress, seedName, seedPos, isCurrentBoxel);
        }

        private void ApplyExternalResults(BoxelProgress boxel, List<SpanshSystemSearchResult> results)
        {
            BoxelTracker.MergeExternalSystems(
                boxel,
                results.Select(s => (s.Id64, s.Name, new Position(s.X, s.Y, s.Z))));

            RebuildStarList(boxel);
            RenderRevision++;

            if (AutoCopyMode == AutoCopyMode.Arrive && !IsInspectingRemoteBoxel)
            {
                TryAutoCopyNextUnvisited();
            }
        }

        #region Ship State and Jump Range
        private void ShipChanged(object? sender, ShipInfo? e)
        {
            if (e is null)
                return;

            JumpRange = e.CalcJumpRangeCurrentCargo();
        }

        private void ShipCargoUpdated(object? sender, ShipInfo? e)
        {
            if (e == null)
                return;

            JumpRange = e.CalcJumpRangeCurrentCargo();
        }

        private void ShipStatsUpdated(object? sender, ShipInfo? e)
        {
            if (e == null)
                return;

            JumpRange = e.CalcJumpRangeCurrentCargo();
        }

        private void OnFSDTarget(object? sender, StarSystem e)
        {
            if (CurrentBoxel == null)
                return;
            var contains = CurrentBoxel.Contains(e.Address);

            if (contains.contains)
            {
                SelectedStarAddress = e.Address;
            }
        }
        #endregion

        #region Bookmark Management
        private ObservableCollection<BoxelBookmark> _bookmarks = [];
        public ObservableCollection<BoxelBookmark> Bookmarks
        {
            get => _bookmarks;
            private set => SetProperty(ref _bookmarks, value);
        }
        private BoxelBookmark? _selectedBookmark;
        public BoxelBookmark? SelectedBookmark
        {
            get => _selectedBookmark;
            set
            {
                if (SetProperty(ref _selectedBookmark, value) && value is not null)
                {
                    _ = OpenBookmarkAsync(value);
                }
            }
        }

        public string? SelectedBookmarkNote
        {
            get => _selectedBookmark?.Note;
            set
            {
                if (_selectedBookmark == null)
                    return;
                _selectedBookmark.Note = value;
                _ = databaseProvider.UpsertBoxelBookmarkAsync(_selectedBookmark);
                OnPropertyChanged(nameof(SelectedBookmarkNote));
            }
        }
        private bool _isCurrentBoxelBookmarked;
        public bool IsCurrentBoxelBookmarked
        {
            get => _isCurrentBoxelBookmarked;
            private set => SetProperty(ref _isCurrentBoxelBookmarked, value);
        }

        public ICommand ToggleBookmarkCommand { get; }
        public ICommand RemoveBookmarkCommand { get; }

        private void UpdateBookmarkState()
        {
            IsCurrentBoxelBookmarked = CurrentBoxel is { } b &&
                                       Bookmarks.Any(bm => bm.BoxelId == b.BoxelId);
        }

        private async Task LoadBookmarksAsync()
        {
            var loaded = await databaseProvider.GetBoxelBookmarksAsync();
            Bookmarks = new ObservableCollection<BoxelBookmark>(loaded);
            UpdateBookmarkState();
        }

        private async Task ToggleCurrentBoxelBookmarkAsync()
        {
            if (CurrentBoxel is not { } boxel)
                return;

            var existing = Bookmarks.FirstOrDefault(bm => bm.BoxelId == boxel.BoxelId);
            if (existing is not null)
            {
                Bookmarks.Remove(existing);
                UpdateBookmarkState();
                await databaseProvider.DeleteBoxelBookmarkAsync(existing.BoxelId);
                return;
            }

            BoxelStar? seed = boxel.VisitedStars.Values.FirstOrDefault(s => s.IsCurrent)
                           ?? boxel.VisitedStars.Values.FirstOrDefault()
                           ?? boxel.KnownUnvisitedStars.Values.FirstOrDefault();

            if (seed is null)
                return;

            var bookmark = new BoxelBookmark(
                BoxelId: boxel.BoxelId,
                BoxelName: boxel.DisplayName,
                MassCode: boxel.MassCode,
                SeedSystemAddress: seed.SystemAddress,
                SeedSystemName: seed.Name,
                SeedStarPos: seed.StarPos,
                CreatedUtc: DateTime.UtcNow);

            Bookmarks.Insert(0, bookmark);
            UpdateBookmarkState();
            await databaseProvider.UpsertBoxelBookmarkAsync(bookmark);
        }

        private async Task RemoveBookmarkAsync(BoxelBookmark? bookmark)
        {
            if (bookmark is null || !Bookmarks.Remove(bookmark))
                return;

            UpdateBookmarkState();
            await databaseProvider.DeleteBoxelBookmarkAsync(bookmark.BoxelId);
        }

        public async Task OpenBookmarkAsync(BoxelBookmark bookmark)
        {
            bool isCurrentBoxel = _sharedData.CurrentSystem is { } cur &&
                                  BoxelTracker.GetBoxelId(cur.Address) == bookmark.BoxelId;

            IsInspectingRemoteBoxel = !isCurrentBoxel;
            await LoadBoxelAsync(
                bookmark.SeedSystemAddress,
                bookmark.SeedSystemName,
                bookmark.SeedStarPos,
                isCurrentBoxel);
            ClearNavigationHistory();
            OnPropertyChanged(nameof(SelectedBookmarkNote));
        }
        #endregion

        #endregion

        #region Cancellation and Disposal
        private CancellationToken ResetFetchToken()
        {
            _fetchCts?.Cancel();
            _fetchCts?.Dispose();
            _fetchCts = new CancellationTokenSource();
            return _fetchCts.Token;
        }

        public void Dispose()
        {
            settings.BoxelMapSettings.EnabledMassCodes = [.. EnabledMassCodes];
            _sharedData.CurrentSystemChanged.Unsubscribe(OnCurrentSystemChanged);
            _sharedData.ShipChangedEvent.Unsubscribe(ShipChanged);
            _sharedData.ShipCargoUpdatedEvent.Unsubscribe(ShipCargoUpdated);
            _sharedData.ShipStatsUpdated.Unsubscribe(ShipStatsUpdated);
            _sharedData.FSDTarget.Unsubscribe(OnFSDTarget);
            _sharedData.StoreLive.Unsubscribe(OnSharedDataLive);
            _sharedData.CurrentRouteChanged.Unsubscribe(OnCurrentRouteChanged);
            ((JournalManager)journalManager).OnStatusFileUpdate.Unsubscribe(OnStatusChange);
            var cacheSnapshot = _sharedData.SpanshBoxelCache.GetAllEntriesOldestFirst();
            if (cacheSnapshot.Count > 0)
            {
                Task.Run(() => databaseProvider.SaveSpanshBoxelCacheAsync(cacheSnapshot))
                    .Wait(TimeSpan.FromSeconds(3));
            }
            _fetchCts?.Cancel();
            _fetchCts?.Dispose();
            _cacheAgeTimer.Stop();
        }

        #endregion

        public override string ToString()
        {
            return "Boxel Map";
        }
    }
}