using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Colonisation.Planner;
using ODEliteTracker.Models.Settings;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.SystemMap
{
    /// <summary>A system the user has bookmarked in the planner.</summary>
    public sealed class PlannerBookmarkVM(PlannerBookmark bookmark) : ODObservableObject
    {
        public PlannerBookmark Bookmark { get; } = bookmark;
        public ulong Address => Bookmark.Address;
        public string Name => Bookmark.Name;

        public string Note
        {
            get => Bookmark.Note;
            set
            {
                if (value == Bookmark.Note)
                    return;
                Bookmark.Note = value;
                OnPropertyChanged(nameof(Note));
            }
        }

        private ColonyBuildCount? count;
        /// <summary>Null when the journals have nothing about it.</summary>
        public ColonyBuildCount? Count
        {
            get => count;
            set
            {
                if (SetProperty(ref count, value))
                    OnPropertyChanged(nameof(HasSites));
            }
        }
        public bool HasSites => Count?.Building > 0;

        private bool isKept = true;
        /// <summary>False once it is removed. It is still listed until the panel is closed, in case that was a mistake.</summary>
        public bool IsKept { get => isKept; set => SetProperty(ref isKept, value); }

        private bool isCurrent;
        /// <summary>The one on the map.</summary>
        public bool IsCurrent { get => isCurrent; set => SetProperty(ref isCurrent, value); }
    }

    /// <summary>Systems to find again, such as a friend's or one to colonise later.</summary>
    public sealed class PlannerBookmarksVM : ODObservableObject
    {
        private readonly ColonisationSettings settings;
        private readonly Action save;
        private List<PlannerBookmarkVM> all;
        private ulong current;

        /// <param name="open">Shows a system on the map.</param>
        /// <param name="save">Called when any of them change.</param>
        public PlannerBookmarksVM(ColonisationSettings settings, Action<PlannerBookmarkVM> open, Action save)
        {
            this.settings = settings;
            this.save = save;
            all = [.. settings.PlannerBookmarks.Select(x => new PlannerBookmarkVM(x))];

            OpenCommand = new ODRelayCommand(x =>
            {
                if (x is not PlannerBookmarkVM bookmark)
                    return;
                IsOpen = false;
                open(bookmark);
            });
            KeepCommand = new ODRelayCommand(x =>
            {
                if (x is PlannerBookmarkVM bookmark)
                    SetKept(bookmark, !bookmark.IsKept);
            });
            CloseCommand = new ODRelayCommand(_ => IsOpen = false);
            Refresh();
        }

        public ICommand OpenCommand { get; }
        public ICommand KeepCommand { get; }
        public ICommand CloseCommand { get; }

        public event EventHandler? Opened;
        /// <summary>Raised when any are added or removed.</summary>
        public event EventHandler? Changed;

        private bool isOpen;
        public bool IsOpen
        {
            get => isOpen;
            set
            {
                if (!SetProperty(ref isOpen, value))
                    return;

                if (value)
                {
                    Opened?.Invoke(this, EventArgs.Empty);
                    return;
                }

                all.RemoveAll(x => !x.IsKept);
                Refresh();
                // For the notes
                save();
            }
        }

        private bool isReading;
        public bool IsReading
        {
            get => isReading;
            set
            {
                if (SetProperty(ref isReading, value))
                    OnPropertyChanged(nameof(Status));
            }
        }

        private IReadOnlyList<PlannerBookmarkVM> shown = [];
        public IReadOnlyList<PlannerBookmarkVM> Shown { get => shown; private set => SetProperty(ref shown, value); }

        public IReadOnlyList<ulong> Addresses => [.. all.Select(x => x.Address)];

        public string Status => (Shown.Count == all.Count ? Loc.Count(all.Count, $"{all.Count} system", $"{all.Count} systems") : Loc.Count(all.Count, $"{Shown.Count} of {all.Count} system", $"{Shown.Count} of {all.Count} systems"))
                                + (IsReading ? Loc.Get(". Counting the builds in your journals") : string.Empty);

        public string EmptyNote => Shown.Count > 0 ? string.Empty
            : all.Count == 0 ? Loc.Get("You have no bookmarks yet. Find any system, then use the bookmark button beside the map to add it.")
            : Loc.Get("Nothing matches.");

        private string searchText = string.Empty;
        /// <summary>Part of a name or a note.</summary>
        public string SearchText
        {
            get => searchText;
            set
            {
                if (SetProperty(ref searchText, value))
                    Refresh();
            }
        }

        public bool Contains(ulong address) => settings.PlannerBookmarks.Exists(x => x.Address == address);

        public void Set(ulong address, string name, bool keep)
        {
            var known = all.Find(x => x.Address == address);
            if (known is null)
            {
                if (!keep)
                    return;
                all.Add(known = new(new() { Address = address, Name = name }) { IsKept = false, IsCurrent = address == current });
            }

            SetKept(known, keep);
            if (!keep && !IsOpen)
                all.Remove(known);
            Refresh();
        }

        public void SetCounts(Dictionary<ulong, ColonyBuildCount> counts)
        {
            foreach (var bookmark in all)
                bookmark.Count = counts.GetValueOrDefault(bookmark.Address);
        }

        public void SetCurrent(ulong address)
        {
            current = address;
            foreach (var bookmark in all)
                bookmark.IsCurrent = bookmark.Address == address;
        }

        private void SetKept(PlannerBookmarkVM bookmark, bool keep)
        {
            if (bookmark.IsKept == keep)
                return;

            bookmark.IsKept = keep;
            if (keep)
                settings.PlannerBookmarks.Add(bookmark.Bookmark);
            else
                settings.PlannerBookmarks.Remove(bookmark.Bookmark);
            save();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void Refresh()
        {
            var search = SearchText.Trim();
            Shown = [.. all.Where(x => x.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || x.Note.Contains(search, StringComparison.OrdinalIgnoreCase))
                           .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)];
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(EmptyNote));
        }
    }
}
