using ODEliteTracker.Localisation;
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
        private readonly NotificationHistoryService history;

        public NotificationHistoryVM(NotificationHistoryService history)
        {
            this.history = history;
            selectedCategory = Categories[0];
            FilteredEntries = new(history.Entries)
            {
                Filter = x => SelectedCategory == Categories[0] || (x as NotificationHistoryEntry)?.Category == SelectedCategory
            };
            ClearCommand = new ODRelayCommand(_ => history.Clear());

            ((INotifyCollectionChanged)history.Entries).CollectionChanged += OnEntriesChanged;
            AddCategories();
        }

        public ListCollectionView FilteredEntries { get; }
        public ObservableCollection<string> Categories { get; } = [Loc.Get("All")];
        public ICommand ClearCommand { get; }

        private string selectedCategory;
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
