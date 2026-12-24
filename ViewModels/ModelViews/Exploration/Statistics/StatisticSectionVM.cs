using ODEliteTracker.Extensions;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Exploration.Statistics;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration.Statistics
{
    /// <summary>One line of a breakdown, which keeps its place as the counts change.</summary>
    public sealed class StatisticRowVM(StatisticSectionVM section, StatisticRow row) : ODObservableObject
    {
        public StatisticSectionVM Section { get; } = section;
        public StatisticRow Row { get; private set; } = row;

        public void Update(StatisticRow updated)
        {
            Row = updated;
            OnPropertyChanged(nameof(Row));
        }
    }

    /// <summary>A choice of which of a line's places to list.</summary>
    public sealed record LocationFilter(string English, Predicate<StatisticLocation> IsMatch)
    {
        // These are kept while the language changes
        public string Name => Loc.Get(English);

        public static LocationFilter All { get; } = new("All", _ => true);
        public static LocationFilter Terraformable { get; } = new("Terraformable", x => x.IsTerraformable);
        public static LocationFilter Mapped { get; } = new("Mapped", x => x.IsMapped);
        public static LocationFilter NotMapped { get; } = new("Not Mapped", x => !x.IsMapped);
        public static LocationFilter FirstDiscovered { get; } = new("First Discovered", x => x.IsFirstDiscovered);
        public static LocationFilter FirstMapped { get; } = new("First Mapped", x => x.IsFirstMapped);
        public static LocationFilter FirstLogged { get; } = new("First Logged", x => x.IsFirstLogged);
        public static LocationFilter FullyScanned { get; } = new("Fully Scanned", x => x.IsFullyScanned);
    }

    /// <summary>A breakdown, such as the planets. Only one line of them all is selected at a time.</summary>
    public sealed class StatisticSectionVM(string name, Action<StatisticRowVM> onSelected, params LocationFilter[] filters) : ODObservableObject
    {
        public string Name { get; } = name;
        public IReadOnlyList<LocationFilter> Filters { get; } = [LocationFilter.All, .. filters];
        public bool HasFilters => Filters.Count > 1;
        public ObservableCollection<StatisticRowVM> Rows { get; } = [];
        public bool IsEmpty => Rows.Count == 0;

        private StatisticRowVM? selectedRow;
        public StatisticRowVM? SelectedRow
        {
            get => selectedRow;
            set
            {
                if (SetProperty(ref selectedRow, value) && value is not null)
                    onSelected(value);
            }
        }

        public void Update(IReadOnlyList<StatisticRow> rows)
        {
            Rows.MatchTo(rows, x => x.Row.Key, x => x.Key, x => new StatisticRowVM(this, x));
            for (var i = 0; i < rows.Count; i++)
                Rows[i].Update(rows[i]);
            OnPropertyChanged(nameof(IsEmpty));
        }
    }
}
