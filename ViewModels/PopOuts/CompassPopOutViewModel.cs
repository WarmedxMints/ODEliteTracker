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
    /// <summary>Somewhere to go that isn't a bookmark, such as a saved rig map.</summary>
    public sealed record CompassPlace(ulong SystemAddress, string BodyName, double Latitude, double Longitude);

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
            this.sharedData.BodyLeft += OnBodyLeft;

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
            CompassSettings.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(CompassSettingsViewModel.ShowAngleWithArrow))
                    UpdateTarget();
            };
            ClearTargetCommand = new ODRelayCommand(OnClearTarget, (_) => CurrentTarget != null);
            OpenBookmarksCommand = new ODRelayCommand<Window>(OnOpenBookmarks);

            if (this.sharedData.IsLive && this.sharedData.LastSurfaceStatus is { } status)
                JournalManager_OnStatusFileUpdate(this, status);
        }

        protected override void Dispose()
        {
            ((JournalManager)this.journalManager).OnStatusFileUpdate -= JournalManager_OnStatusFileUpdate;
            journalManager.StopStatusWatcher(this);

            this.sharedData.StoreLive -= OnStoreLive;
            this.sharedData.CurrentSystemChanged -= OnCurrentSystemChanged;
            this.sharedData.BodyLeft -= OnBodyLeft;

            this.bookmarkData.StoreLive -= BookmarkData_StoreLive;
            this.bookmarkData.BookmarksUpdated -= BookmarkData_BookmarksUpdated;
        }

        private readonly IManageJournalEvents journalManager;
        private readonly SharedDataStore sharedData;
        private readonly BookmarkDataStore bookmarkData;
        private readonly ISharedInstancePool pool;
        private readonly SettingsStore settings;
        private const double LowAltitude = 1000;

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

        private string wrongBody = string.Empty;
        /// <summary>Which planet the target is on, when we are at another. Empty if not.</summary>
        public string WrongBody
        {
            get => wrongBody;
            private set => SetProperty(ref wrongBody, value);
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
                UpdateTarget();
            }
        }

        #region Commands
        public ICommand ClearTargetCommand { get; }
        public ICommand OpenBookmarksCommand { get; }

        // What the target was set to from elsewhere in the app
        private CompassPlace? place;
        private bool IsPlace => place != null && IsTarget(ToText(place.Latitude), ToText(place.Longitude));

        public void SetTarget(CompassPlace to)
        {
            SelectedBookmark = null;
            TargetLat = ToText(to.Latitude);
            TargetLon = ToText(to.Longitude);
            place = to;
            UpdateTarget();
        }

        private static string ToText(double degrees) => degrees.ToString("0.######", CultureInfo.InvariantCulture);

        private bool IsTarget(string latitude, string longitude) => latitude == TargetLat && longitude == TargetLon;

        private void OnClearTarget(object? obj)
        {
            place = null;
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
            // Something on its way to another system isn't for here
            if (ValidLat && ValidLon && (!IsPlace || place?.SystemAddress == sharedData.CurrentSystem.Address))
                manager.Instance.StartAt(IsPlace ? place?.BodyName : SelectedBookmark?.BodyName ?? lastPosition?.BodyName, CurrentTarget.Latitude, CurrentTarget.Longitude);
            else if (lastPosition is { } position)
                manager.Instance.StartAt(position.BodyName, position.Latitude, position.Longitude);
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
                CompassSettings.SetCompassVis(false, false, false, false);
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

            // Such as a jump from close to a body, when the game doesn't say we left it
            if (isNearBody && CurrentSystem != null && CurrentSystem.Address != e.Address)
                ClearTargetFrom(null);

            var isAnother = CurrentSystem?.Address != e.Address;
            CurrentSystem = new StarSystemVM(e, settings);
            FillBookmarks(isAnother);
        }

        private bool isNearBody;
        private string? nearBody;
        // The status can still have a position for a moment after leaving
        private bool isLeaving;

        private void OnBodyLeft(object? sender, long bodyId)
        {
            ClearTargetFrom(bodyId);
            isLeaving = true;
        }

        /// <summary>Clears the target if it was on a body that we left, or on any if there is no ID.</summary>
        private void ClearTargetFrom(long? bodyId)
        {
            isNearBody = false;
            if (!CompassSettings.ClearTargetWhenLeavingBody)
                return;

            // It could be where we are going next
            if (IsPlace && !string.Equals(place?.BodyName, nearBody, StringComparison.OrdinalIgnoreCase))
                return;
            if (bodyId != null && SelectedBookmark is { } bookmark && bookmark.BodyId != bodyId && IsTarget(bookmark.LatString, bookmark.LonString))
                return;

            OnClearTarget(null);
        }

        private void BookmarkData_StoreLive(object? sender, bool e)
        {
            if (e)
            {
                BookmarkData_BookmarksUpdated(null, EventArgs.Empty);
            }
        }

        private void BookmarkData_BookmarksUpdated(object? sender, EventArgs e) => FillBookmarks(false);

        private void FillBookmarks(bool isAnotherSystem)
        {
            // Emptying the list also empties this
            var selected = SelectedBookmark;
            CurrentSystemBookmarks.ClearCollection();
            var systemBookmark = bookmarkData.Bookmarks.FirstOrDefault(x => x.Address == CurrentSystem?.Address);

            if (systemBookmark == null || systemBookmark.Bookmarks.Count == 0)
                return;

            var bookmarks = systemBookmark.Bookmarks.Select(x => new BookmarkVM(x));

            CurrentSystemBookmarks.AddRange(bookmarks);

            // Unless the target was changed since. Saving gives them all new IDs
            if (!isAnotherSystem && selected != null && IsTarget(selected.LatString, selected.LonString)
                && (CurrentSystemBookmarks.FirstOrDefault(x => x.Id == selected.Id)
                    ?? CurrentSystemBookmarks.FirstOrDefault(x => x.BodyId == selected.BodyId && x.BookmarkName == selected.BookmarkName)) is { } same)
            {
                SelectedBookmark = same;
                return;
            }

            // Such as one that was typed in, and may have just been saved
            if (ValidLat && ValidLon && (!isAnotherSystem || IsPlace))
            {
                SelectedBookmark = CurrentSystemBookmarks.FirstOrDefault(x => IsTarget(x.LatString, x.LonString));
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

            var inShip = e.Flags.HasFlag(StatusFlags.InMainShip) || e.Flags.HasFlag(StatusFlags.InFighter);

            CompassSettings.SetCompassVis(hasLatLong, onFoot, inSrv, inShip);

            if (!hasLatLong)
                isLeaving = false;
            else if (!isLeaving)
                isNearBody = true;

            if (hasLatLong == false)
            {
                lastPosition = null;
                Heading = 0;
                UpdateTarget();
                return;
            }

            lastPosition = e;
            if (!isLeaving)
                nearBody = e.BodyName;
            Heading = e.Heading;
            UpdateTarget();
        }

        // Also when the target is changed, as the game writes nothing while we are still
        private void UpdateTarget()
        {
            CompassSettings.SetHasTarget(ValidLat && ValidLon);

            // Not known for one that was typed in
            var targetBody = IsPlace ? place?.BodyName : SelectedBookmark is { } bookmark && IsTarget(bookmark.LatString, bookmark.LonString) ? bookmark.BodyName : null;
            var isWrong = lastPosition != null && ValidLat && ValidLon && !string.IsNullOrEmpty(targetBody) && !string.IsNullOrEmpty(lastPosition.BodyName)
                && !string.Equals(targetBody, lastPosition.BodyName, StringComparison.OrdinalIgnoreCase);
            WrongBody = isWrong ? Loc.Format($"Wrong planet. The target is on {targetBody}") : string.Empty;
            if (isWrong)
            {
                TargetHeading = null;
                TargetText = string.Empty;
                return;
            }

            if (lastPosition is not { } position || currentTarget == null || !ValidLat || !ValidLon)
            {
                TargetHeading = null;
                TargetText = string.Empty;
                return;
            }

            var distance = position.Altitude < LowAltitude ? CompassMath.CalculateDistance(position.Latitude,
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

            // Hills matter too much lower down, and there is no need for it in an SRV
            var isFlying = position.Flags.HasFlag(StatusFlags.InMainShip) || position.Flags.HasFlag(StatusFlags.InFighter);
            if (isFlying && position.Altitude >= LowAltitude
                && CompassMath.CalculateDescentAngle(position.Latitude, position.Longitude, position.Altitude,
                                                     currentTarget.Latitude, currentTarget.Longitude, position.PlanetRadius) is { } descent)
            {
                TargetText += $" {(CompassSettings.ShowAngleWithArrow ? '↓' : '-')}{descent:N0}°";
            }
        }
    }
}