using ODEliteTracker.Models.History;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;

namespace ODEliteTracker.Stores
{
    /// <summary>
    /// Keeps the live events since the app started or the commander changed, for the history view.
    /// Live events are only saved to the database later, and some are never saved, so it can't rely on that alone.
    /// </summary>
    public sealed class HistoryStore : LogProcessorBase
    {
        private readonly Lock entriesLock = new();
        private readonly List<HistoryEntry> entries = [];

        public HistoryStore(IManageJournalEvents journalManager)
        {
            _ = journalManager.RegisterLogProcessor(this);
        }

        public override string StoreName => "History";
        public override bool ShowLogParserActivity => false;

        public ODEventHandler<HistoryEntry> EntryAdded = new();

        /// <summary>Oldest first.</summary>
        public List<HistoryEntry> GetLiveEntries()
        {
            lock (entriesLock)
            {
                return [.. entries];
            }
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            var entry = HistoryEntry.FromLive(evt);

            lock (entriesLock)
            {
                entries.Add(entry);
            }
            EntryAdded.Invoke(this, entry);
        }

        public override void ClearData()
        {
            lock (entriesLock)
            {
                entries.Clear();
            }
        }
    }
}
