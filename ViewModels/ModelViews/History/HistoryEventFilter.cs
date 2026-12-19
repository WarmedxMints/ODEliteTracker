using EliteJournalReader;
using ODEliteTracker.Models.History;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.History
{
    /// <summary>The events the user has chosen to see in the history view.</summary>
    public sealed class HistoryEventFilter
    {
        private readonly HashSet<JournalTypeEnum> hiddenEvents;

        /// <param name="hiddenEvents">The saved set, updated as the user makes changes.</param>
        public HistoryEventFilter(HashSet<JournalTypeEnum> hiddenEvents)
        {
            this.hiddenEvents = hiddenEvents;
            Events = [.. HistoryEvents.All.Select(x => new HistoryEventFilterItem(this, HistoryEvents.GetName(x), [x]))];
            Groups = [.. HistoryEvents.Groups.Select(x => new HistoryEventFilterItem(this, x.Name, x.Types))];
            ShowAllCommand = new ODRelayCommand(_ => Set(HistoryEvents.All, true));
            HideAllCommand = new ODRelayCommand(_ => Set(HistoryEvents.All, false));
            ResetCommand = new ODRelayCommand(_ => Reset());
        }

        public event EventHandler? Changed;

        public IReadOnlyList<HistoryEventFilterItem> Events { get; }
        public IReadOnlyList<HistoryEventFilterItem> Groups { get; }
        public ICommand ShowAllCommand { get; }
        public ICommand HideAllCommand { get; }
        public ICommand ResetCommand { get; }

        public List<JournalTypeEnum> ShownEvents => [.. HistoryEvents.All.Where(IsShown)];

        public bool IsShown(JournalTypeEnum type) => !hiddenEvents.Contains(type);

        internal void Set(IEnumerable<JournalTypeEnum> types, bool shown)
        {
            if (shown)
                hiddenEvents.ExceptWith(types);
            else
                hiddenEvents.UnionWith(types);

            OnChanged();
        }

        private void Reset()
        {
            hiddenEvents.Clear();
            hiddenEvents.UnionWith(HistoryEvents.HiddenByDefault);
            OnChanged();
        }

        private void OnChanged()
        {
            foreach (var item in Events)
                item.Refresh();
            foreach (var item in Groups)
                item.Refresh();

            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A tick box for one event or a group of them.</summary>
    public sealed class HistoryEventFilterItem(HistoryEventFilter filter, string name, IReadOnlyList<JournalTypeEnum> types) : ODObservableObject
    {
        public string Name { get; } = name;

        /// <summary>Null when only some of the group is shown.</summary>
        public bool? IsShown
        {
            get
            {
                int shown = types.Count(filter.IsShown);
                return shown == types.Count ? true : shown == 0 ? false : null;
            }
            // Anything partly shown becomes fully shown first
            set => filter.Set(types, IsShown != true);
        }

        internal void Refresh() => OnPropertyChanged(nameof(IsShown));
    }
}
