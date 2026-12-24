using ODEliteTracker.Localisation;
using ODEliteTracker.Services;
using ODMVVM.Commands;
using ODMVVM.Events;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews
{
    public sealed class AppLogContainer : ODObservableObject, IDisposable, ISharedInstance
    {
        private readonly AppLogService _appLogService;

        public ObservableCollection<AppLogEntry> Entries { get; } = [];
        public ObservableCollection<string> Categories { get; } = [Loc.Get("All")];
        public ICollectionView FilteredEntries { get; }

        private string _selectedCategory;
        public string SelectedCategory
        {
            get => _selectedCategory;
            set
            {
                if (_selectedCategory == value)
                    return;
                _selectedCategory = value;
                OnPropertyChanged(nameof(SelectedCategory));
                FilteredEntries.Refresh();
            }
        }

        private bool _errorsOnly;
        public bool ErrorsOnly
        {
            get => _errorsOnly;
            set
            {
                if (_errorsOnly == value)
                    return;
                _errorsOnly = value;
                OnPropertyChanged(nameof(ErrorsOnly));
                FilteredEntries.Refresh();
            }
        }

        public bool SharedIsLive => true;

        public ODEventHandler<bool> SharedInstanceLive => new();
        public ICommand ClearCommand { get; }

        public AppLogContainer(AppLogService appLogService)
        {
            _appLogService = appLogService;
            _selectedCategory = Categories[0];

            // Hydrate in normal chronological order (oldest -> newest)
            foreach (var entry in _appLogService.GetHistory())
            {
                Entries.Add(entry);
                EnsureCategoryExists(entry.Category);
            }

            FilteredEntries = CollectionViewSource.GetDefaultView(Entries);
            FilteredEntries.Filter = FilterEntry;

            ClearCommand = new ODRelayCommand((_) => Clear());
            _appLogService.MessageLogged += OnMessageLogged;
        }

        private void OnMessageLogged(object? sender, AppLogEntry entry)
        {
            EnsureCategoryExists(entry.Category);
            Entries.Add(entry);

            if (Entries.Count > 250)
            {
                Entries.RemoveAt(0);
            }
        }

        private void EnsureCategoryExists(string category)
        {
            if (!string.IsNullOrWhiteSpace(category) && !Categories.Contains(category))
            {
                Categories.Add(category);
            }
        }

        private bool FilterEntry(object obj)
        {
            if (obj is not AppLogEntry entry)
                return false;

            if (ErrorsOnly && entry.Level != AppLogLevel.Error)
                return false;

            if (SelectedCategory != Categories[0] && !string.Equals(entry.Category, SelectedCategory, StringComparison.OrdinalIgnoreCase))
                return false;

            return true;
        }

        public void Clear()
        {
            Entries.Clear();
        }

        public void Dispose()
        {
            _appLogService.MessageLogged -= OnMessageLogged;
            Entries.Clear();
        }
    }
}