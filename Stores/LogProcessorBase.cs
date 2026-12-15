using EliteJournalReader;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;

namespace ODEliteTracker.Stores
{
    public abstract class LogProcessorBase : IProcessJournalLogs
    {
        public abstract string StoreName { get; }
        public virtual Dictionary<JournalTypeEnum, bool> EventsToParse => [];

        private bool isLive;
        public bool IsLive
        {
            get => isLive;
            set
            {
                if (isLive == value)
                    return;
                isLive = value;
                StoreLive?.Invoke(this, value);
            }
        }

        public virtual bool ShowLogParserActivity { get; } = true;
        public ODEventHandler<bool> StoreLive = new();

        public virtual void ClearData() { }

        public virtual void Dispose() { }

        public virtual void SaveData() { }

        public virtual DateTime GetJournalAge(DateTime defaultAge)
        {
            return defaultAge;
        }

        public virtual Task ParseHistoryStream(JournalEntry entry)
        {
            if (!IsLive && EventsToParse.TryGetValue(entry.EventType, out bool value) && value == false)
            {
                return Task.CompletedTask;
            }
            ParseJournalEvent(entry);
            return Task.CompletedTask;
        }

        public virtual void ParseJournalEvent(JournalEntry evt) { }

        public virtual void RunAfterParsingHistory() { }

        public virtual void RunBeforeParsingHistory(int currentCmdrId) { }

        public virtual void SetStoreLiveStatus(bool v)
        {
            IsLive = v;
        }
    }
}