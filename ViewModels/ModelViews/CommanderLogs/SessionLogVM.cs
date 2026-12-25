using ODEliteTracker.Extensions;
using ODEliteTracker.Models.CommanderLogs;
using ODEliteTracker.Models.Exploration.Statistics;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;

namespace ODEliteTracker.ViewModels.ModelViews.CommanderLogs
{
    /// <summary>What was done in one session.</summary>
    /// <param name="columns">How many columns of cards there is room for.</param>
    public sealed class SessionLogVM(int columns) : ODObservableObject
    {
        private SessionLog? log;

        public bool IsEmpty => log is null;
        public string Summary => log?.Summary ?? string.Empty;
        public IReadOnlyList<StatisticTile> Tiles => log?.Tiles ?? [];
        public ObservableCollection<SessionKillRow> Kills { get; } = [];
        public ObservableCollection<SessionThargoidRow> Thargoids { get; } = [];
        public ObservableCollection<SessionTradeRow> Trades { get; } = [];
        public IReadOnlyList<IReadOnlyList<LogGroup>> Groups { get; private set; } = [];

        /// <param name="value">Null for nothing.</param>
        public void Show(SessionLog? value)
        {
            log = value;
            // Changed in place, so the lists stay where they were scrolled to
            Kills.MatchTo(value?.Kills ?? [], x => x, x => x, x => x);
            Thargoids.MatchTo(value?.Thargoids ?? [], x => x, x => x, x => x);
            Trades.MatchTo(value?.Trades ?? [], x => x, x => x, x => x);
            Groups = LogGroup.Share(value?.Groups ?? [], columns);
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(Tiles));
            OnPropertyChanged(nameof(Groups));
        }
    }
}
