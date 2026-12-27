using EliteJournalReader;
using ODEliteTracker.Models.History;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.History
{
    /// <summary>The events the user has chosen, to see in the history view or to send to their own server.</summary>
    public sealed class HistoryEventFilter
    {
        private readonly HashSet<JournalTypeEnum> saved;
        private readonly bool savesShown;
        private readonly IReadOnlyList<JournalTypeEnum> all;

        /// <param name="hiddenEvents">The saved set, updated as the user makes changes.</param>
        public HistoryEventFilter(HashSet<JournalTypeEnum> hiddenEvents) : this(hiddenEvents, false, HistoryEvents.All, HistoryEvents.Groups) { }

        /// <param name="saved">The saved set, updated as the user makes changes.</param>
        /// <param name="savesShown">Whether that is the events which are ticked, or those which aren't.</param>
        public HistoryEventFilter(HashSet<JournalTypeEnum> saved, bool savesShown, IReadOnlyList<JournalTypeEnum> all, IReadOnlyList<HistoryEventGroup> groups)
        {
            this.saved = saved;
            this.savesShown = savesShown;
            this.all = all;
            Events = [.. all.Select(x => new HistoryEventFilterItem(this, HistoryEvents.GetName(x), [x]))];
            Groups = [.. groups.Select(x => new HistoryEventFilterItem(this, x.Name, x.Types))];
            ShowAllCommand = new ODRelayCommand(_ => Set(all, true));
            HideAllCommand = new ODRelayCommand(_ => Set(all, false));
            ResetCommand = new ODRelayCommand(_ => Reset());
        }

        public event EventHandler? Changed;

        public IReadOnlyList<HistoryEventFilterItem> Events { get; }
        public IReadOnlyList<HistoryEventFilterItem> Groups { get; }
        public ICommand ShowAllCommand { get; }
        public ICommand HideAllCommand { get; }
        public ICommand ResetCommand { get; }

        /// <summary>The default is what to hide, so there isn't one when the saved set is what to show.</summary>
        public bool HasDefault => !savesShown;

        public List<JournalTypeEnum> ShownEvents => [.. all.Where(IsShown)];

        public bool IsShown(JournalTypeEnum type) => saved.Contains(type) == savesShown;

        internal void Set(IEnumerable<JournalTypeEnum> types, bool shown)
        {
            if (shown == savesShown)
                saved.UnionWith(types);
            else
                saved.ExceptWith(types);

            OnChanged();
        }

        private void Reset()
        {
            saved.Clear();
            saved.UnionWith(HistoryEvents.HiddenByDefault);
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
