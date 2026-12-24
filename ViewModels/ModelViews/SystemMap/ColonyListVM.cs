using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Colonisation.Planner;
using ODEliteTracker.Models.Settings;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.SystemMap
{
    public sealed record ColonySortChoice(ColonySorting Sorting, string Name);

    public sealed record ColonyMinChoice(int Builds, string Name);

    /// <summary>One system the commander has claimed or has a plan for.</summary>
    public sealed class ColonyCardVM(ulong address, string name) : ODObservableObject
    {
        public ulong Address { get; } = address;
        public string Name { get; } = name;

        private ColonyBuildCount? count;
        /// <summary>Null until the journals were read.</summary>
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
        /// <summary>Whatever is being built counts, as it is somewhere the user is busy with.</summary>
        public int Total => Count is null ? 0 : Count.Orbital + Count.Surface + Count.Building;

        private bool isFavourite;
        public bool IsFavourite { get => isFavourite; set => SetProperty(ref isFavourite, value); }

        private bool isCurrent;
        /// <summary>The one on the map.</summary>
        public bool IsCurrent { get => isCurrent; set => SetProperty(ref isCurrent, value); }
    }

    /// <summary>The commander's colonies, with ways to leave out those that are only there to get somewhere else.</summary>
    public sealed class ColonyListVM : ODObservableObject
    {
        private readonly ColonisationSettings settings;
        private readonly Action save;
        private Dictionary<ulong, ColonyBuildCount> counts = [];
        private ulong current;

        /// <param name="open">Shows a system on the map.</param>
        /// <param name="save">Called when the favourites change.</param>
        public ColonyListVM(ColonisationSettings settings, Action<ColonyCardVM> open, Action save)
        {
            this.settings = settings;
            this.save = save;
            sorting = Sortings.FirstOrDefault(x => x.Sorting == settings.ColonySorting) ?? Sortings[0];
            minBuilds = MinChoices.FirstOrDefault(x => x.Builds == settings.ColonyMinBuilds) ?? MinChoices[0];

            OpenCommand = new ODRelayCommand(x =>
            {
                if (x is not ColonyCardVM card)
                    return;
                IsOpen = false;
                open(card);
            });
            FavouriteCommand = new ODRelayCommand(x => ToggleFavourite(x as ColonyCardVM));
            CloseCommand = new ODRelayCommand(_ => IsOpen = false);
        }

        public ICommand OpenCommand { get; }
        public ICommand FavouriteCommand { get; }
        public ICommand CloseCommand { get; }

        /// <summary>Raised so that the numbers are only read when they are looked at.</summary>
        public event EventHandler? Opened;

        private bool isOpen;
        public bool IsOpen
        {
            get => isOpen;
            set
            {
                if (!SetProperty(ref isOpen, value))
                    return;

                if (value)
                    Opened?.Invoke(this, EventArgs.Empty);
                else
                    // One that is no longer a favourite stays until now, in case it was a mistake
                    Refresh();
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

        public IReadOnlyList<ColonyCardVM> All { get; private set; } = [];

        private IReadOnlyList<ColonyCardVM> shown = [];
        public IReadOnlyList<ColonyCardVM> Shown { get => shown; private set => SetProperty(ref shown, value); }

        public string Status => (Shown.Count == All.Count ? Loc.Count(All.Count, $"{All.Count} system", $"{All.Count} systems") : Loc.Count(All.Count, $"{Shown.Count} of {All.Count} system", $"{Shown.Count} of {All.Count} systems"))
                                + (IsReading ? Loc.Get(". Counting the builds in your journals") : string.Empty);

        public string EmptyNote => Shown.Count > 0 ? string.Empty
            : All.Count == 0 ? Loc.Get("You have no colonies or plans yet. Search for a system to plan one.")
            : FavouritesOnly && !All.Any(x => x.IsFavourite) ? Loc.Get("You have no favourites yet. Use the star on a system to add it.")
            : Loc.Get("Nothing matches.");

        #region Filters
        private string searchText = string.Empty;
        public string SearchText
        {
            get => searchText;
            set
            {
                if (SetProperty(ref searchText, value))
                    Refresh();
            }
        }

        public bool FavouritesOnly
        {
            get => settings.FavouriteColoniesOnly;
            set
            {
                if (value == settings.FavouriteColoniesOnly)
                    return;
                settings.FavouriteColoniesOnly = value;
                OnPropertyChanged(nameof(FavouritesOnly));
                Refresh();
            }
        }

        public IReadOnlyList<ColonyMinChoice> MinChoices { get; } =
        [
            new(0, Loc.Get("Any number of builds")),
            new(2, Loc.Format($"{2} or more builds")),
            new(3, Loc.Format($"{3} or more builds")),
            new(5, Loc.Format($"{5} or more builds")),
            new(10, Loc.Format($"{10} or more builds")),
        ];

        private ColonyMinChoice minBuilds;
        public ColonyMinChoice MinBuilds
        {
            get => minBuilds;
            set
            {
                if (value is null || !SetProperty(ref minBuilds, value))
                    return;
                settings.ColonyMinBuilds = value.Builds;
                Refresh();
            }
        }

        public IReadOnlyList<ColonySortChoice> Sortings { get; } =
        [
            new(ColonySorting.Name, Loc.Get("Sort by name")),
            new(ColonySorting.MostBuilds, Loc.Get("Most builds first")),
            new(ColonySorting.FewestBuilds, Loc.Get("Fewest builds first")),
        ];

        private ColonySortChoice sorting;
        public ColonySortChoice Sorting
        {
            get => sorting;
            set
            {
                if (value is null || !SetProperty(ref sorting, value))
                    return;
                settings.ColonySorting = value.Sorting;
                Refresh();
            }
        }
        #endregion

        public void SetSystems(IReadOnlyDictionary<ulong, string> systems)
        {
            All = [.. systems.Select(x => new ColonyCardVM(x.Key, x.Value)
            {
                Count = counts.GetValueOrDefault(x.Key),
                IsFavourite = settings.FavouriteColonies.Contains(x.Key),
                IsCurrent = x.Key == current,
            }).OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)];
            Refresh();
        }

        public void SetCounts(Dictionary<ulong, ColonyBuildCount> value)
        {
            counts = value;
            foreach (var card in All)
                card.Count = value.GetValueOrDefault(card.Address);
            Refresh();
        }

        public void SetCurrent(ulong address)
        {
            current = address;
            foreach (var card in All)
                card.IsCurrent = card.Address == address;
        }

        private void ToggleFavourite(ColonyCardVM? card)
        {
            if (card is null)
                return;

            card.IsFavourite = !card.IsFavourite;
            if (card.IsFavourite)
                settings.FavouriteColonies.Add(card.Address);
            else
                settings.FavouriteColonies.Remove(card.Address);
            save();
        }

        private void Refresh()
        {
            var search = SearchText.Trim();
            var cards = All.Where(x => x.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                                       && (!FavouritesOnly || x.IsFavourite)
                                       // Anything not counted yet could have more
                                       && (x.IsFavourite || x.Count is null || x.Total >= MinBuilds.Builds));
            Shown = Sorting.Sorting switch
            {
                ColonySorting.MostBuilds => [.. cards.OrderByDescending(x => x.Total)],
                ColonySorting.FewestBuilds => [.. cards.OrderBy(x => x.Total)],
                _ => [.. cards],
            };
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(EmptyNote));
        }
    }
}
