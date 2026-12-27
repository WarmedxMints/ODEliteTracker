using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    public sealed record EngineerSortVM(EngineerSort Sort, string Name)
    {
        public override string ToString() => Name;
    }

    /// <summary>The ship or on foot engineers, with the one whose details are shown. Laid out like the game's own list.</summary>
    public sealed class EngineerListVM : ODObservableObject
    {
        private readonly IReadOnlyList<EngineerVM> all;
        private readonly Func<EngineerListSettings> settings;

        public EngineerListVM(IReadOnlyList<EngineerVM> engineers, Func<EngineerListSettings> settings)
        {
            all = engineers;
            this.settings = settings;
            items = Find();
            selected = items.FirstOrDefault();
            ClearSearchCommand = new ODRelayCommand(_ => SearchText = string.Empty);
        }

        public ICommand ClearSearchCommand { get; }

        public IReadOnlyList<EngineerSortVM> Sorts { get; } =
        [
            new(EngineerSort.Rank, Loc.Get("By access level")),
            new(EngineerSort.Name, Loc.Get("By name")),
            new(EngineerSort.Distance, Loc.Get("By distance"))
        ];

        public EngineerSortVM SelectedSort
        {
            get => Sorts.FirstOrDefault(x => x.Sort == settings().Sort) ?? Sorts[0];
            set
            {
                if (value == null || value.Sort == settings().Sort)
                    return;

                settings().Sort = value.Sort;
                OnPropertyChanged();
                UpdateItems();
            }
        }

        public bool IsReversed
        {
            get => settings().Reversed;
            set
            {
                if (value == settings().Reversed)
                    return;

                settings().Reversed = value;
                OnPropertyChanged();
                UpdateItems();
            }
        }

        private string searchText = string.Empty;
        public string SearchText
        {
            get => searchText;
            set
            {
                if (!SetProperty(ref searchText, value ?? string.Empty))
                    return;

                OnPropertyChanged(nameof(IsSearching));
                UpdateItems();
            }
        }
        public bool IsSearching => SearchText.Length > 0;
        public bool NothingFound => Items.Count == 0;

        private IReadOnlyList<EngineerVM> items;
        public IReadOnlyList<EngineerVM> Items => items;

        private EngineerVM? selected;
        /// <summary>Kept while a search hides them.</summary>
        public EngineerVM? Selected
        {
            get => selected;
            set
            {
                //The list clears it when its items change
                if (value == null || value == selected)
                    return;

                selected = value;
                OnPropertyChanged();
                IsHelpOpen = false;
            }
        }

        private bool isHelpOpen;
        public bool IsHelpOpen
        {
            get => isHelpOpen;
            set => SetProperty(ref isHelpOpen, value);
        }

        public string Summary { get; private set; } = string.Empty;

        /// <param name="hasPermit">Whether the commander can go to an engineer's system. Gives null if not known.</param>
        public void Update(Func<string, EngineerStanding?> getStanding, Position? position, string summary, Func<EngineerVM, bool?>? hasPermit = null)
        {
            foreach (var engineer in all)
                engineer.Update(getStanding(engineer.Name), position, hasPermit?.Invoke(engineer));

            Summary = summary;
            OnPropertyChanged(nameof(Summary));
            UpdateItems();
        }

        private void UpdateItems()
        {
            var found = Find();

            if (found.SequenceEqual(items))
                return;

            items = found;
            OnPropertyChanged(nameof(Items));
            OnPropertyChanged(nameof(NothingFound));
            OnPropertyChanged(nameof(Selected));
        }

        private List<EngineerVM> Find()
        {
            var search = SearchText.Trim();
            var found = search.Length == 0 ? all : all.Where(x => x.Matches(search));

            var (sort, reversed) = (settings().Sort, settings().Reversed);

            if (sort == EngineerSort.Name)
                return [.. reversed ? found.OrderByDescending(x => x.Name, StringComparer.CurrentCulture) : found.OrderBy(x => x.Name, StringComparer.CurrentCulture)];

            //Those of the same rank stay in order of name either way
            Func<EngineerVM, double> key = sort == EngineerSort.Distance ? x => x.Away ?? 0 : x => -x.Standing;
            return [.. (reversed ? found.OrderByDescending(key) : found.OrderBy(key)).ThenBy(x => x.Name, StringComparer.CurrentCulture)];
        }
    }
}
