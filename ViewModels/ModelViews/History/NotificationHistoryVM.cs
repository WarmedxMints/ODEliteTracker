using ODEliteTracker.Services;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows.Data;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.History
{
    public sealed class NotificationHistoryVM : ODObservableObject, IDisposable
    {
        private const string allCategories = "All";
        private readonly NotificationHistoryService history;

        public NotificationHistoryVM(NotificationHistoryService history)
        {
            this.history = history;
            FilteredEntries = new(history.Entries)
            {
                Filter = x => SelectedCategory == allCategories || (x as NotificationHistoryEntry)?.Category == SelectedCategory
            };
            ClearCommand = new ODRelayCommand(_ => history.Clear());

            ((INotifyCollectionChanged)history.Entries).CollectionChanged += OnEntriesChanged;
            AddCategories();
        }

        public ListCollectionView FilteredEntries { get; }
        public ObservableCollection<string> Categories { get; } = [allCategories];
        public ICommand ClearCommand { get; }

        private string selectedCategory = allCategories;
        public string SelectedCategory
        {
            get => selectedCategory;
            set
            {
                if (selectedCategory == value)
                    return;
                selectedCategory = value;
                OnPropertyChanged(nameof(SelectedCategory));
                FilteredEntries.Refresh();
            }
        }

        private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e) => AddCategories();

        private void AddCategories()
        {
            foreach (var category in history.Entries.Select(x => x.Category).Except(Categories).ToList())
                Categories.Add(category);
        }

        public void Dispose()
        {
            ((INotifyCollectionChanged)history.Entries).CollectionChanged -= OnEntriesChanged;
            // The service outlives this, so would keep the view in memory
            FilteredEntries.DetachFromSourceCollection();
        }
    }
}
