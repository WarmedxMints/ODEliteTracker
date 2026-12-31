using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Database.DTOs;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Bookmarks;
using ODEliteTracker.Models.EventArgs;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Bookmarks;
using ODMVVM.Commands;
using ODMVVM.Events;
using ODMVVM.Extensions;
using ODMVVM.Services.MessageBox;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels
{
    public sealed class BookmarkManagerViewModel : ODObservableObject, IDisposable, ISharedInstance
    {
        private readonly SharedDataStore dataStore;
        private readonly BookmarkDataStore bookmarkData;
        private readonly EdsmApiService edsmApiService;
        private readonly SettingsStore settings;

        public BookmarkManagerViewModel(SharedDataStore dataStore,
                                        BookmarkDataStore bookmarkData,
                                        EdsmApiService edsmApiService,
                                        SettingsStore settings)
        {
            this.dataStore = dataStore;
            this.bookmarkData = bookmarkData;
            this.edsmApiService = edsmApiService;
            this.settings = settings;

            this.bookmarkData.StoreLive.Subscribe(BookmarkData_StoreLive);
            this.bookmarkData.BookmarksUpdated.Subscribe(BookmarkData_BookmarksUpdated);

            this.dataStore.BodyAdded.Subscribe(OnBodyAdded);
            this.dataStore.SystemBodiesUpdated.Subscribe(OnBodiesUpdated);

            SelectSystemCommand = new ODRelayCommand<SystemBookmarkVM>(SelectSystem);
            OpenWebsiteCommand = new ODAsyncRelayCommand<Website>(OnOpenWebsite, (_) => SelectedSystem != null);
            ImportBookmarks = new ODRelayCommand(OnImportBookmarks);
            ExportBookmarks = new ODRelayCommand(OnExportBookmarks, (_) => Bookmarks.Count > 0);
            SaveBookmarksCommand = new ODAsyncRelayCommand(SaveBookmarks, () => DataChanged);
            AddCurrentSystemCommand = new ODRelayCommand(AddCurrentSystem, (_) => this.dataStore.CurrentSystem != null
                            && Bookmarks.FirstOrDefault(x => x.Address == dataStore.CurrentSystem?.Address) == null);
            AddBookmarkCommand = new ODRelayCommand<BookmarkVM>(OnAddBookmark, (vm) => SelectedSystem != null && !SelectedSystem.Bookmarks.Contains(vm));
            UpdateBookmarkCommand = new ODRelayCommand<BookmarkVM>(OnUpdateBookmark, (bookmark) => bookmark != null && bookmark.CloneOf != null);
            DeleteBookmarkCommand = new ODRelayCommand<BookmarkVM>(OnDeleteBookmark, (bookmark) => bookmark != null && bookmark.CloneOf != null);
            SelectBookmarkCommand = new ODRelayCommand<BookmarkVM>(OnSetSelectedBookmark);
            DeleteSystemBookmarkCommand = new ODRelayCommand<SystemBookmarkVM>(DeleteSystemBookmark);
            UseCurrentPositionCommand = new ODRelayCommand(_ => UseCurrentPosition(), _ => IsInSelectedSystem && Position != null);

            if (this.bookmarkData.IsLive)
                BookmarkData_StoreLive(null, true);

            SortedBookmarks = new CollectionViewSource()
            {
                Source = Bookmarks,
            };

            SortedBookmarks.SortDescriptions.Add(new(nameof(SystemBookmarkVM.Name), System.ComponentModel.ListSortDirection.Ascending));
            SortedBookmarks.IsLiveSortingRequested = true;
        }

        public void Dispose()
        {
            if (dataChanged)
                OnDataChanged.Invoke(this, EventArgs.Empty);
            bookmarkData.StoreLive.Unsubscribe(BookmarkData_StoreLive);
            bookmarkData.BookmarksUpdated.Unsubscribe(BookmarkData_BookmarksUpdated);
            dataStore.BodyAdded.Unsubscribe(OnBodyAdded);
            dataStore.SystemBodiesUpdated.Unsubscribe(OnBodiesUpdated);
        }

        public ODEventHandler OnDataChanged = new();
        #region Properties
        public bool IsBusy => bookmarkData.IsLive;
        public bool SharedIsLive => bookmarkData.IsLive;

        public ODEventHandler<bool> SharedInstanceLive { get; } = new();

        public double UiScale
        {
            get => settings.UiScale;
            set
            {
                if (settings.UiScale == value)
                    return;
                settings.UiScale = value;
                OnPropertyChanged(nameof(UiScale));
            }
        }

        private ObservableCollection<SystemBookmarkVM> systemBookmarks = [];
        public ObservableCollection<SystemBookmarkVM> Bookmarks
        {
            get => systemBookmarks;
            set
            {
                systemBookmarks = value;
                OnPropertyChanged(nameof(Bookmarks));
            }
        }

        public CollectionViewSource SortedBookmarks { get; }

        private SystemBookmarkVM? selectedSystem;
        public SystemBookmarkVM? SelectedSystem
        {
            get => selectedSystem;
            set
            {
                if (selectedSystem == value)
                    return;
                selectedSystem = value;
                SelectedBookmark = null;
                OnPropertyChanged(nameof(SelectedSystem));
                OnPropertyChanged(nameof(CurrentSystemNotes));
            }
        }
        public string? CurrentSystemNotes { get => selectedSystem?.Notes; set { if (selectedSystem != null && value != null) { selectedSystem.Notes = value; DataChanged = true; } } }
        private string? bookmarkName;
        public string? BookmarkName { get => bookmarkName; set { bookmarkName = value; OnPropertyChanged(nameof(BookmarkName)); } }

        private string? description;
        public string? Description { get => description; set { description = value; OnPropertyChanged(nameof(Description)); } }

        private double latitude;
        public double Latitude { get => latitude; set { latitude = value; OnPropertyChanged(nameof(Latitude)); } }

        private bool validLat = true;
        public bool ValidLat { get => validLat; set { validLat = value; OnPropertyChanged(nameof(ValidLat)); } }

        private string latString = string.Empty;
        public string LatString { get => latString; set { latString = value; if (double.TryParse(value, CultureInfo.InvariantCulture, out var lat)) { ValidLat = lat >= -90 && lat <= 90; latitude = lat; } OnPropertyChanged(nameof(LatString)); } }

        private double longitude;
        public double Longitude { get => longitude; set { longitude = value; OnPropertyChanged(nameof(Longitude)); } }

        private bool validLon = true;
        public bool ValidLon { get => validLon; set { validLon = value; OnPropertyChanged(nameof(ValidLon)); } }

        private string lonString = string.Empty;
        public string LonString { get => lonString; set { lonString = value; if (double.TryParse(value, CultureInfo.InvariantCulture, out var lon)) { ValidLon = lon <= 180 && lon >= -180; longitude = lon; } OnPropertyChanged(nameof(LonString)); } }
        private BookmarkVM? selectedBookmark;
        public BookmarkVM? SelectedBookmark
        {
            get => selectedBookmark;
            set
            {
                selectedBookmark = value;
                var body = SelectedSystem?.Bodies.FirstOrDefault(x => x.ID == selectedBookmark?.BodyId);
                selectedBody = body;
                OnPropertyChanged(nameof(SelectedBookmark));
                OnPropertyChanged(nameof(SelectedBody));
            }
        }
        private BookmarkBody? selectedBody;
        public BookmarkBody? SelectedBody
        {
            get => selectedBody;
            set
            {
                selectedBody = value;
                // What was typed for one that isn't added yet is kept
                var typed = selectedBookmark is { CloneOf: null } ? selectedBookmark : null;
                selectedBookmark = selectedBody == null ? null : new BookmarkVM(selectedBody);
                if (selectedBookmark != null && typed != null && SelectedSystem?.Bookmarks.Contains(typed) != true)
                {
                    selectedBookmark.BookmarkName = typed.BookmarkName;
                    selectedBookmark.Description = typed.Description;
                    selectedBookmark.LatString = typed.LatString;
                    selectedBookmark.LonString = typed.LonString;
                }
                OnPropertyChanged(nameof(SelectedBody));
                OnPropertyChanged(nameof(SelectedBookmark));
            }
        }
        private bool dataChanged;
        public bool DataChanged
        {
            get => dataChanged;
            set
            {
                dataChanged = value;
                OnPropertyChanged(nameof(DataChanged));
                SaveBookmarksCommand.RaiseCanExecuteChanged();
            }
        }
        #endregion

        #region Commands
        public ICommand SelectSystemCommand { get; }
        public ICommand OpenWebsiteCommand { get; }
        public ICommand ImportBookmarks { get; }
        public ICommand ExportBookmarks { get; }
        public ODAsyncRelayCommand SaveBookmarksCommand { get; }
        public ICommand AddCurrentSystemCommand { get; }
        public ODRelayCommand<BookmarkVM> AddBookmarkCommand { get; }
        public ODRelayCommand<BookmarkVM> UpdateBookmarkCommand { get; }
        public ODRelayCommand<BookmarkVM> DeleteBookmarkCommand { get; }
        public ICommand SelectBookmarkCommand { get; }
        public ICommand DeleteSystemBookmarkCommand { get; }
        public ICommand UseCurrentPositionCommand { get; }
        #endregion

        #region Command Methods
        // For the current system, until it has a bookmark to put it in
        private (string? Body, double Latitude, double Longitude)? place;

        private bool IsInSelectedSystem => SelectedSystem != null && SelectedSystem.Address == dataStore.CurrentSystem?.Address;
        private StatusFileEvent? Position => dataStore.LastSurfaceStatus is { } status && status.Flags.HasFlag(StatusFlags.HasLatLong) ? status : null;

        /// <summary>Shows the bookmark for a place in the current system, or starts a new one for it.</summary>
        public void StartAt(string? bodyName, double latitude, double longitude)
        {
            place = (bodyName, latitude, longitude);
            if (Bookmarks.FirstOrDefault(x => x.Address == dataStore.CurrentSystem?.Address) is not { } system)
                return;

            SelectedSystem = system;
            if (system.Bookmarks.FirstOrDefault(x => IsBody(x.BodyName, bodyName) && Math.Abs(x.Latitude - latitude) < SamePlace && Math.Abs(x.Longitude - longitude) < SamePlace) is { } known)
            {
                place = null;
                OnSetSelectedBookmark(known);
                return;
            }
            StartNew();
        }

        /// <summary>In degrees, less than the last place the game gives.</summary>
        private const double SamePlace = 0.000001;

        private static bool IsBody(string? name, string? other) => string.IsNullOrEmpty(other) || string.Equals(name, other, StringComparison.OrdinalIgnoreCase);

        private void StartNew()
        {
            if (place is not { } at || SelectedSystem is not { } system)
                return;

            place = null;
            var isKnown = !string.IsNullOrEmpty(at.Body);
            var body = isKnown ? system.Bodies.FirstOrDefault(x => IsBody(x.Name, at.Body)) : selectedBody ?? system.Bodies.FirstOrDefault();
            if (body == null && isKnown && dataStore.CurrentSystem?.Bodies.Values.FirstOrDefault(x => IsBody(x.BodyName, at.Body)) is { } found)
            {
                body = new(found.BodyId, found.BodyName, found.BodyNameLocal);
                system.Bodies.AddItem(body);
            }
            if (body == null)
                return;

            SelectedBody = body;
            FillIn(at.Latitude, at.Longitude);
        }

        private void FillIn(double latitude, double longitude)
        {
            if (selectedBookmark == null)
                return;
            selectedBookmark.LatString = latitude.ToString("0.######", CultureInfo.InvariantCulture);
            selectedBookmark.LonString = longitude.ToString("0.######", CultureInfo.InvariantCulture);
        }

        private void UseCurrentPosition()
        {
            if (Position is not { } position || !IsInSelectedSystem)
                return;

            // One that is being changed stays that one, if it is on this body
            if (selectedBookmark != null && IsBody(selectedBookmark.BodyName, position.BodyName))
            {
                FillIn(position.Latitude, position.Longitude);
                return;
            }
            place = (position.BodyName, position.Latitude, position.Longitude);
            StartNew();
        }

        private void SelectSystem(SystemBookmarkVM vM)
        {
            SelectedSystem = vM;
        }
        private async Task OnOpenWebsite(Website website)
        {
            if (SelectedSystem == null)
                return;

            switch (website)
            {
                case Website.Inara:
                    WebsiteService.OpenInara(SelectedSystem.Name);
                    break;
                case Website.Spansh:
                    WebsiteService.OpenSpansh(SelectedSystem.Address);
                    break;
                case Website.Edsm:
                    if (string.IsNullOrEmpty(SelectedSystem.EdsmUrl))
                    {
                        var ret = await edsmApiService.GetSystemUrlAsync(SelectedSystem.Address);

                        if (ret != null)
                        {
                            SelectedSystem.EdsmUrl = ret;
                            WebsiteService.OpenEdsm(ret);
                            return;
                        }
                        return;
                    }
                    WebsiteService.OpenEdsm(SelectedSystem.EdsmUrl);
                    break;
            }
        }
        private void OnImportBookmarks(object? obj)
        {
            if (BookmarkDataStore.ImportBookmarks() is not { } imported)
                return;

            var message = imported.Count == 0 ? Loc.Get("There are no bookmarks in that file.")
                : AddBookmarks(imported) is > 0 and var added ? Loc.Count(added, $"Added {added} bookmark.\nSave your changes to keep them.", $"Added {added} bookmarks.\nSave your changes to keep them.")
                : Loc.Get("You already have everything in that file.");

            ODDialogService.ShowWithOwner(null, Loc.Get("Import Bookmarks"), message);
        }

        /// <summary>Adds the ones that aren't here yet. Nothing that is already here is changed, other than empty notes.</summary>
        /// <returns>How many systems and places were added or given notes.</returns>
        internal int AddBookmarks(IEnumerable<SystemBookmarkDTO> imported)
        {
            var added = 0;

            foreach (var system in imported)
            {
                var places = (system.Bookmarks ?? []).Where(x => x != null).ToList();
                var known = Bookmarks.FirstOrDefault(x => x.Address == system.Address);

                if (known == null)
                {
                    //Its places are added below
                    system.Bookmarks = [];
                    dataStore.Systems.TryGetValue(system.Address, out var starSystem);
                    known = new SystemBookmarkVM(new SystemBookmark(system), starSystem);
                    Bookmarks.AddItem(known);
                    added++;
                }
                else if (string.IsNullOrWhiteSpace(known.Notes) && !string.IsNullOrWhiteSpace(system.Notes))
                {
                    known.Notes = system.Notes;
                    added++;
                }

                foreach (var place in places)
                {
                    if (known.Bookmarks.Any(x => x.BodyId == place.BodyId && x.BookmarkName == place.BookmarkName && x.Latitude == place.Latitude && x.Longitude == place.Longitude))
                        continue;

                    //The database needs both
                    place.BodyName ??= string.Empty;
                    place.BodyNameLocal ??= string.Empty;

                    known.Bookmarks.AddItem(new BookmarkVM(new Bookmark(place)));
                    added++;

                    if (!known.Bodies.Any(x => x.ID == place.BodyId))
                        known.Bodies.AddItem(new(place.BodyId, place.BodyName, place.BodyNameLocal));
                }
            }

            if (added > 0)
            {
                DataChanged = true;
                SelectedSystem ??= Bookmarks.FirstOrDefault();
                OnPropertyChanged(nameof(CurrentSystemNotes));
            }

            return added;
        }
        private void OnExportBookmarks(object? obj)
        {
            _ = bookmarkData.ExportBookmarks(Bookmarks);
        }
        private async Task SaveBookmarks()
        {
            await bookmarkData.SaveBookMarks(Bookmarks);
            DataChanged = false;
        }
        private void AddCurrentSystem(object? obj)
        {
            if (dataStore.CurrentSystem == null)
                return;

            var newBookmark = new SystemBookmarkVM(dataStore.CurrentSystem);
            Bookmarks.AddItem(newBookmark);
            SelectedSystem = newBookmark;
            SelectedBody = newBookmark.Bodies.FirstOrDefault();
            StartNew();
            DataChanged = true;
        }
        private void OnAddBookmark(BookmarkVM vM)
        {
            if (SelectedSystem == null)
                return;
            vM.CloneOf = null;
            SelectedSystem.Bookmarks.AddItem(vM);
            if (selectedBody != null)
                selectedBookmark = new BookmarkVM(selectedBody);
            DataChanged = true;
            OnPropertyChanged(nameof(SelectedBookmark));
        }
        private void OnUpdateBookmark(BookmarkVM bookmark)
        {
            bookmark.UpdateClone();
            SelectedBookmark = selectedBody == null ? null : new BookmarkVM(selectedBody);
            DataChanged = true;
        }
        private void OnDeleteBookmark(BookmarkVM bookmark)
        {
            if (SelectedSystem == null || bookmark.CloneOf == null)
                return;
            var result = ODDialogService.ShowWithOwner(null, Loc.Get("Delete?"), Loc.Format($"Delete Bookmark {bookmark.CloneOf.BookmarkName}?"), MessageBoxButton.YesNo);

            if (result == MessageBoxResult.Yes)
            {
                var removed = SelectedSystem.Bookmarks.RemoveItem(bookmark.CloneOf);
                DataChanged = removed;
                SelectedBookmark = selectedBody == null ? null : new BookmarkVM(selectedBody);
            }
        }
        private void OnSetSelectedBookmark(BookmarkVM bookmark)
        {
            if (bookmark != null)
            {
                SelectedBookmark = bookmark.Clone();
            }
        }
        private void DeleteSystemBookmark(SystemBookmarkVM systemBookmark)
        {
            var result = ODDialogService.ShowWithOwner(null, Loc.Get("Delete?"), Loc.Format($"Delete Bookmark {systemBookmark.Name}?"), MessageBoxButton.YesNo);

            if (result == MessageBoxResult.Yes)
            {
                var removed = Bookmarks.RemoveItem(systemBookmark);
                DataChanged = removed;
                if (removed)
                {
                    SelectedSystem = null;
                    SelectedBookmark = null;
                }
            }
        }
        #endregion

        #region Event Methods
        private void BookmarkData_StoreLive(object? sender, bool e)
        {
            if (e)
            {
                BookmarkData_BookmarksUpdated(null, EventArgs.Empty);
            }

            OnPropertyChanged(nameof(IsBusy));
            SharedInstanceLive.Invoke(this, true);
        }

        private void BookmarkData_BookmarksUpdated(object? sender, EventArgs e)
        {
            Bookmarks.ClearCollection();

            List<SystemBookmarkVM> bookmarks = [];
            foreach (var mark in bookmarkData.Bookmarks)
            {
                dataStore.Systems.TryGetValue(mark.Address, out var starySystem);
                var systemBookmark = new SystemBookmarkVM(mark, starySystem);
                bookmarks.Add(systemBookmark);
            }
            Bookmarks.AddRange(bookmarks);
            var system = Bookmarks.FirstOrDefault(system => system.Address == (selectedSystem?.Address ?? dataStore.CurrentSystem?.Address));
            SelectedSystem = system;
            SelectedSystem ??= Bookmarks.FirstOrDefault();
            SelectedBody = SelectedSystem?.Bodies?.FirstOrDefault(x => x.ID == selectedBody?.ID);
            SelectedBody ??= SelectedSystem?.Bodies?.FirstOrDefault();
            SortedBookmarks?.View?.Refresh();
        }

        private void OnBodiesUpdated(object? sender, StarSystem e)
        {
            var knownSystem = Bookmarks.FirstOrDefault(x => x.Address == e.Address);

            if (knownSystem == null)
                return;

            foreach (var body in e.Bodies)
            {
                var knownBody = knownSystem.Bodies.FirstOrDefault(x => x.ID == body.Key);

                if (knownBody != null)
                    continue;

                knownSystem.Bodies.AddItem(new(body.Key, body.Value.BodyName, body.Value.BodyNameLocal));
            }

            knownSystem.Bodies.Sort((x, y) => string.Compare(x.Name, y.Name));

            SelectedBody ??= knownSystem.Bodies.FirstOrDefault();
        }

        private void OnBodyAdded(object? sender, BodyAddedEventArgs e)
        {
            var knownSystem = Bookmarks.FirstOrDefault(x => x.Address == e.System.Address);

            if (knownSystem == null)
                return;

            var knownBody = knownSystem.Bodies.FirstOrDefault(x => x.ID == e.Body.BodyId);

            if (knownBody != null)
                return;

            knownSystem.Bodies.AddItem(new(e.Body.BodyId, e.Body.BodyName, e.Body.BodyNameLocal));

            knownSystem.Bodies.Sort((x, y) => string.Compare(x.Name, y.Name));

            SelectedBody ??= knownSystem.Bodies.FirstOrDefault();
        }
        #endregion

        public override string ToString()
        {
            return Loc.Get("Bookmark Manager");
        }
    }
}