using ODEliteTracker.Controls;
using System.Windows.Media;
using EliteJournalReader.Events;
using Newtonsoft.Json.Linq;
using ODCompass;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Bookmarks;
using ODEliteTracker.ViewModels.ModelViews.Compass;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Commands;
using ODMVVM.Extensions;
using ODMVVM.Helpers;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.PopOuts
{
    public class CompassPopOutViewModel : PopOutViewModel, IWatchStatus
    {
        public CompassPopOutViewModel(IManageJournalEvents journalManager, SharedDataStore sharedData, BookmarkDataStore bookmarkData, ISharedInstancePool pool, SettingsStore settings)
        {
            this.journalManager = journalManager;
            this.sharedData = sharedData;
            this.bookmarkData = bookmarkData;
            this.pool = pool;
            this.settings = settings;
            ((JournalManager)this.journalManager).OnStatusFileUpdate += JournalManager_OnStatusFileUpdate;
            this.journalManager.StartStatusWatcher(this);

            this.sharedData.StoreLive += OnStoreLive;
            this.sharedData.CurrentSystemChanged += OnCurrentSystemChanged;

            if (this.sharedData.IsLive)
            {
                OnStoreLive(null, true);
            }

            this.bookmarkData.StoreLive += BookmarkData_StoreLive;
            this.bookmarkData.BookmarksUpdated += BookmarkData_BookmarksUpdated;

            if (bookmarkData.IsLive)
            {
                BookmarkData_StoreLive(null, true);
            }
            ClearTargetCommand = new ODRelayCommand(OnClearTarget, (_) => CurrentTarget != null);
            OpenBookmarksCommand = new ODRelayCommand<Window>(OnOpenBookmarks);
        }

        protected override void Dispose()
        {
            ((JournalManager)this.journalManager).OnStatusFileUpdate -= JournalManager_OnStatusFileUpdate;
            journalManager.StopStatusWatcher(this);

            this.sharedData.StoreLive -= OnStoreLive;
            this.sharedData.CurrentSystemChanged -= OnCurrentSystemChanged;

            this.bookmarkData.StoreLive -= BookmarkData_StoreLive;
            this.bookmarkData.BookmarksUpdated -= BookmarkData_BookmarksUpdated;
        }

        private readonly IManageJournalEvents journalManager;
        private readonly SharedDataStore sharedData;
        private readonly BookmarkDataStore bookmarkData;
        private readonly ISharedInstancePool pool;
        private readonly SettingsStore settings;

        public override string Name => Loc.Get("Compass");
        public override bool IsLive => sharedData.IsLive;
        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.Compass);

        private CompassSettingsViewModel compassSettings = new();
        public CompassSettingsViewModel CompassSettings
        {
            get => compassSettings;
            set
            {
                compassSettings = value;
                OnPropertyChanged(nameof(CompassSettings));
            }
        }
        private BookmarkViewModel currentTarget = new();
        public BookmarkViewModel CurrentTarget
        {
            get
            {
                return currentTarget;
            }
            set
            {
                currentTarget = value;
                OnPropertyChanged(nameof(CurrentTarget));
            }
        }

        private double heading;
        public double Heading
        {
            get => heading;
            set
            {
                heading = value;
                OnPropertyChanged(nameof(Heading));
            }
        }

        private double? targetHeading;
        /// <summary>Null when there is no target or we aren't near a planet</summary>
        public double? TargetHeading
        {
            get => targetHeading;
            set
            {
                targetHeading = value;
                OnPropertyChanged(nameof(TargetHeading));
            }
        }

        private string targetText = string.Empty;
        public string TargetText
        {
            get => targetText;
            set
            {
                targetText = value;
                OnPropertyChanged(nameof(TargetText));
            }
        }

        private bool validLat;
        public bool ValidLat
        {
            get => validLat;
            set
            {
                validLat = value;
                OnPropertyChanged(nameof(ValidLat));
            }
        }

        private string targetLat = string.Empty;
        public string TargetLat
        {
            get => targetLat;
            set
            {
                ValidLat = double.TryParse(value, CultureInfo.InvariantCulture, out var lat) && lat >= -90 && lat <= 90;

                if (ValidLat)
                {
                    CurrentTarget.Latitude = lat;
                }
                targetLat = value;
                OnPropertyChanged(nameof(TargetLat));
                UpdateTarget();
            }
        }

        // Where we last were, or null when not near a planet
        private StatusFileEvent? lastPosition;

        private bool validLon;
        public bool ValidLon
        {
            get => validLon;
            set
            {
                validLon = value;
                OnPropertyChanged(nameof(ValidLon));
            }

        }

        private string targetLon = string.Empty;
        public string TargetLon
        {
            get => targetLon;
            set
            {
                ValidLon = double.TryParse(value, CultureInfo.InvariantCulture, out var lon) && lon <= 180 && lon >= -180;
                if (ValidLon)
                {
                    CurrentTarget.Longitude = lon;
                }
                targetLon = value;
                OnPropertyChanged(nameof(TargetLon));
                UpdateTarget();
            }
        }


        public Visibility TargetInfoVis
        {
            get
            {
                return IsMouseOver ? Visibility.Visible :
                    CompassSettings.HideTargetInfo ? Visibility.Hidden : Visibility.Visible;
            }
        }

        private StarSystemVM? currentSystem;
        public StarSystemVM? CurrentSystem
        {
            get => currentSystem;
            set
            {
                currentSystem = value;
                OnPropertyChanged(nameof(CurrentSystem));
            }
        }

        private ObservableCollection<BookmarkVM> currentSystemBookmarks = [];
        public ObservableCollection<BookmarkVM> CurrentSystemBookmarks
        {
            get
            {
                return currentSystemBookmarks;
            }
            set
            {
                currentSystemBookmarks = value;
                OnPropertyChanged(nameof(CurrentSystemBookmarks));
            }
        }

        private BookmarkVM? selectedBookmark;
        public BookmarkVM? SelectedBookmark
        {
            get => selectedBookmark;
            set
            {
                selectedBookmark = value;
                if (selectedBookmark != null)
                {
                    TargetLon = selectedBookmark.LonString;
                    TargetLat = selectedBookmark.LatString;
                }
                OnPropertyChanged(nameof(SelectedBookmark));
            }
        }

        #region Commands
        public ICommand ClearTargetCommand { get; }
        public ICommand OpenBookmarksCommand { get; }

        private void OnClearTarget(object? obj)
        {
            // So the same one can be picked again
            SelectedBookmark = null;
            CurrentTarget.Reset();
            TargetLat = string.Empty;
            TargetLon = string.Empty;
        }

        private void OnOpenBookmarks(Window owner)
        {
            if (sharedData.CurrentSystem == null)
            {
                return;
            }

            PauseWindowListener = true;
            var manager = pool.Acquire<BookmarkManagerViewModel>();
            EliteTrackerDialogService.ShowBookmarkManager(
                owner, manager.Instance);
            manager.Dispose();
            PauseWindowListener = false;
        }
        #endregion

        internal override void OnResetPosition(object? obj)
        {
            ODWindowPosition.ResetWindowPosition(Position, 900, 300);
        }

        protected override void ParamsUpdated()
        {
            var settings = AdditionalSettings?.ToObject<CompassSettings>();
            CompassSettings.LoadSettings(settings ?? new());
            OnPropertyChanged(nameof(TargetInfoVis));
        }

        public override void OnMouseEnter_Leave(bool mouseLeave)
        {
            base.OnMouseEnter_Leave(mouseLeave);
            OnPropertyChanged(nameof(TargetInfoVis));
        }

        internal override JObject? GetAdditionalSettings()
        {
            return JObject.FromObject(CompassSettings.GetSettings());
        }

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
            {
                OnModelLive();
                CompassSettings.SetCompassVis(false, false, false);
                OnCurrentSystemChanged(null, sharedData.CurrentSystem);
            }
        }

        private void OnCurrentSystemChanged(object? sender, StarSystem? e)
        {
            if (e == null)
            {
                CurrentSystem = null;
                return;
            }

            CurrentSystem = new StarSystemVM(e, settings);
            BookmarkData_BookmarksUpdated(null, EventArgs.Empty);
        }
        private void BookmarkData_StoreLive(object? sender, bool e)
        {
            if (e)
            {
                BookmarkData_BookmarksUpdated(null, EventArgs.Empty);
            }
        }

        private void BookmarkData_BookmarksUpdated(object? sender, EventArgs e)
        {
            CurrentSystemBookmarks.ClearCollection();
            var systemBookmark = bookmarkData.Bookmarks.FirstOrDefault(x => x.Address == CurrentSystem?.Address);

            if (systemBookmark == null || systemBookmark.Bookmarks.Count == 0)
                return;

            var bookmarks = systemBookmark.Bookmarks.Select(x => new BookmarkVM(x));

            CurrentSystemBookmarks.AddRange(bookmarks);

            if (SelectedBookmark != null)
            {
                SelectedBookmark = CurrentSystemBookmarks.FirstOrDefault(x => x.Id == SelectedBookmark.Id);
                return;
            }

            SelectedBookmark = CurrentSystemBookmarks.FirstOrDefault();
        }

        public void JournalManager_OnStatusFileUpdate(object? sender, StatusFileEvent e)
        {
            if (e.CommanderId != settings.SelectedCommanderID)
                return;
            var hasLatLong = e.Flags.HasFlag(StatusFlags.HasLatLong);
            var onFoot = e.Flags2.HasFlag(MoreStatusFlags.OnFootOnPlanet);
            var inSrv = e.Flags.HasFlag(StatusFlags.InSRV);

            CompassSettings.SetCompassVis(hasLatLong, onFoot, inSrv);

            if (hasLatLong == false)
            {
                lastPosition = null;
                Heading = 0;
                UpdateTarget();
                return;
            }

            lastPosition = e;
            Heading = e.Heading;
            UpdateTarget();
        }

        // Also when the target is changed, as the game writes nothing while we are still
        private void UpdateTarget()
        {
            if (lastPosition is not { } position || currentTarget == null || !ValidLat || !ValidLon)
            {
                TargetHeading = null;
                TargetText = string.Empty;
                return;
            }

            var distance = position.Altitude < 1000 ? CompassMath.CalculateDistance(position.Latitude,
                                                                                    position.Longitude,
                                                                                    currentTarget.Latitude,
                                                                                    currentTarget.Longitude,
                                                                                    position.PlanetRadius)
                                                    : CompassMath.CalculateDistanceWithAltitudes(position.Latitude,
                                                                                                 position.Longitude,
                                                                                                 position.Altitude,
                                                                                                 currentTarget.Latitude,
                                                                                                 currentTarget.Longitude,
                                                                                                 0,
                                                                                                 position.PlanetRadius);

            var heading = CompassMath.CalculateHeading(position.Latitude, position.Longitude, currentTarget.Latitude, currentTarget.Longitude);
            TargetHeading = heading;
            TargetText = $"{Math.Round(heading) % 360:N0}° {distance.FormatMeters()}";
        }
    }
}