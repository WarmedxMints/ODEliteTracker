using System.Collections.ObjectModel;

namespace ODEliteTracker.Services
{
    public sealed record NotificationHistoryEntry(string Category, string Header, string Text, DateTime TimestampUtc)
    {
        public string DisplayTime => TimestampUtc.ToLocalTime().ToString("HH:mm:ss");
    }

    /// <summary>The notifications shown since the app started. Only use on the UI thread.</summary>
    public sealed class NotificationHistoryService
    {
        private const int MaxEntries = 250;

        private readonly ObservableCollection<NotificationHistoryEntry> entries = [];

        public NotificationHistoryService()
        {
            Entries = new(entries);
        }

        /// <summary>Oldest first.</summary>
        public ReadOnlyObservableCollection<NotificationHistoryEntry> Entries { get; }

        public void Add(string category, string header, IEnumerable<string?> text)
        {
            entries.Add(new(category, header, string.Join(", ", text.Where(x => !string.IsNullOrWhiteSpace(x))), DateTime.UtcNow));

            while (entries.Count > MaxEntries)
                entries.RemoveAt(0);
        }

        public void Clear() => entries.Clear();
    }
}
