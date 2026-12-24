using ODEliteTracker.Localisation;
using ODEliteTracker.Models.CommanderLogs;
using ODMVVM.ViewModels;
using System.Collections.Specialized;
using System.Windows.Data;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels.ModelViews.CommanderLogs
{
    /// <summary>A choice of which rows to show.</summary>
    public sealed record LogFilter<T>(string Name, Predicate<T> IsMatch);

    /// <summary>One of the logs, newest first until the user sorts it, with a search and a choice of what is in it.</summary>
    public sealed class LogListVM<T> : ODObservableObject, IDisposable where T : LogRow
    {
        /// <summary>Changes all at once, as there can be a hundred thousand rows.</summary>
        private sealed class RowList : List<T>, INotifyCollectionChanged
        {
            public event NotifyCollectionChangedEventHandler? CollectionChanged;

            public void Replace(IEnumerable<T> rows)
            {
                Clear();
                AddRange(rows);
                CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
            }

            public void InsertFirst(T row)
            {
                Insert(0, row);
                CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, row, 0));
            }
        }

        private readonly RowList rows = [];
        private readonly DispatcherTimer searchTimer;

        public LogListVM(params LogFilter<T>[] filters)
        {
            Filters = filters;
            selectedFilter = filters[0];
            Rows = new(rows) { Filter = x => x is T row && selectedFilter.IsMatch(row) && (Search.Length == 0 || row.Matches(Search)) };
            searchTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
            searchTimer.Tick += (_, _) => Refresh();
        }

        public IReadOnlyList<LogFilter<T>> Filters { get; }
        public ListCollectionView Rows { get; }

        private string Search => searchText.Trim();

        private string searchText = string.Empty;
        public string SearchText
        {
            get => searchText;
            set
            {
                if (!SetProperty(ref searchText, value))
                    return;
                searchTimer.Stop();
                searchTimer.Start();
            }
        }

        private LogFilter<T> selectedFilter;
        public LogFilter<T> SelectedFilter
        {
            get => selectedFilter;
            set
            {
                if (value is not null && SetProperty(ref selectedFilter, value))
                    Refresh();
            }
        }

        private bool isLoaded;
        public bool IsEmpty => isLoaded && Rows.Count == 0;
        public string Status => !isLoaded ? string.Empty : Rows.Count == rows.Count ? Loc.Format($"{rows.Count:N0} listed") : Loc.Format($"{Rows.Count:N0} of {rows.Count:N0} listed");

        /// <param name="found">Newest first.</param>
        public void Show(IEnumerable<T> found)
        {
            isLoaded = true;
            rows.Replace(found);
            Update();
        }

        public void Clear()
        {
            isLoaded = false;
            rows.Replace([]);
            Update();
        }

        public void Add(T row)
        {
            rows.InsertFirst(row);
            Update();
        }

        public void Refresh()
        {
            searchTimer.Stop();
            Rows.Refresh();
            Update();
        }

        /// <summary>For a column that has changed in every row.</summary>
        public void RefreshIfSortedBy(string property)
        {
            if (Rows.SortDescriptions.Any(x => x.PropertyName == property))
                Rows.Refresh();
        }

        public IEnumerable<T> All => rows;

        private void Update()
        {
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(Status));
        }

        public void Dispose() => searchTimer.Stop();
    }
}
