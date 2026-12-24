using ODEliteTracker.Database;
using ODEliteTracker.Database.DTOs;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Bookmarks;
using ODEliteTracker.ViewModels.ModelViews.Bookmarks;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.Events;
using ODMVVM.Services.MessageBox;

namespace ODEliteTracker.Stores
{
    public sealed class BookmarkDataStore
    {
        public BookmarkDataStore(IODDatabaseProvider databaseProvider)
        {
            this.databaseProvider = (ODEliteTrackerDatabaseProvider)databaseProvider;

            _initializeLazy = new Lazy<Task>(Initialise);

            _ = Load();
        }
        private readonly ODEliteTrackerDatabaseProvider databaseProvider;
        private Lazy<Task> _initializeLazy;

        public List<SystemBookmark> Bookmarks { get; private set; } = [];

        public ODEventHandler<bool> StoreLive = new();
        public ODEventHandler BookmarksUpdated = new();

        private bool isLive = false;
        public bool IsLive
        {
            get => isLive;
            private set
            {
                if (isLive != value)
                {
                    isLive = value;
                    StoreLive.Invoke(this, value);
                }
            }
        }

        public async Task Load()
        {
            try
            {
                await _initializeLazy.Value;
            }
            catch (Exception)
            {
                _initializeLazy = new Lazy<Task>(Initialise);
                throw;
            }
        }

        private async Task Initialise()
        {
            await UpdateBookmarks();

            IsLive = true;
        }

        internal bool ExportBookmarks(IEnumerable<SystemBookmarkVM> bookmarksToSave)
        {
            if (bookmarksToSave.Any() == false)
                return false;

            var filename = ODDialogService.SaveFileDialog(Loc.Get("Export Bookmarks"), $"{Loc.Get("JSON files")}|*.json");

            if (string.IsNullOrEmpty(filename))
                return false;

            var saved = ODMVVM.Helpers.IO.Json.SaveJson(bookmarksToSave, filename);

            return saved;
        }

        /// <summary>Asks for a file and reads the bookmarks in it. They aren't saved.</summary>
        /// <returns>Null if no file was chosen.</returns>
        internal static List<SystemBookmarkDTO>? ImportBookmarks()
        {
            var filename = ODDialogService.OpenFileDialog(Loc.Get("Import Bookmarks"), "json", $"{Loc.Get("JSON files")}|*.json", 1);

            if (string.IsNullOrEmpty(filename))
                return null;

            return LoadBookmarks(filename);
        }

        /// <returns>Empty if the file has no bookmarks in it.</returns>
        internal static List<SystemBookmarkDTO> LoadBookmarks(string filename) =>
            //Other files can be read, but have nothing that we need
            [.. (ODMVVM.Helpers.IO.Json.LoadJson<List<SystemBookmarkDTO>>(filename) ?? []).Where(x => x?.Address > 0 && !string.IsNullOrEmpty(x.Name))];

        private async Task UpdateBookmarks()
        {
            Bookmarks.Clear();
            var bookmarks = await databaseProvider.GetAllBookmarks();

            if (bookmarks.Count > 0)
            {
                Bookmarks = bookmarks;
            }

            if (IsLive)
            {
                BookmarksUpdated?.Invoke(this, EventArgs.Empty);
            }
        }
        public async Task SaveBookMarks(IEnumerable<SystemBookmarkVM> systems)
        {
            //Only ones that were loaded, so that nothing is lost if loading them failed
            var deleted = Bookmarks.Select(x => x.Address).Except(systems.Select(x => x.Address)).ToList();

            await databaseProvider.SaveBookmarks(systems, deleted);

            await UpdateBookmarks();
            return;
        }
    }
}