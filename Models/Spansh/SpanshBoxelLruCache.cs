using ODEliteTracker.Services;

namespace ODEliteTracker.Models.Spansh
{
    /// <summary>
    /// LRU cache of Spansh star results per boxel. Bounded by entry count AND by total cached stars
    /// (about 140 bytes per star in memory), so memory stays predictable whatever the boxel sizes.
    /// Do not modify a results list after passing it to Set: the star total is counted at that moment.
    /// </summary>
    public class SpanshBoxelLruCache(int maxEntries = 50, int maxStars = 500_000)
    {
        private int _totalStars;

        /// <summary>Entry limit, exposed so persistence code can restore only what fits.</summary>
        public int MaxEntries => maxEntries;

        /// <summary>Total star limit, exposed so persistence code can restore only what fits.</summary>
        public int MaxStars => maxStars;

        private readonly Lock _lock = new();
        private readonly Dictionary<ulong, LinkedListNode<CacheEntry>> _map = new(maxEntries);
        private readonly LinkedList<CacheEntry> _lruList = new();
        private sealed record CacheEntry(ulong BoxelId, List<SpanshSystemSearchResult> Results, bool IncludesNeighbours, DateTime CachedAtUtc);

        public bool TryGet(ulong boxelId, out List<SpanshSystemSearchResult> results, out bool includesNeighbours, out DateTime cachedAtUtc)
        {
            lock (_lock)
            {
                if (_map.TryGetValue(boxelId, out var node))
                {
                    _lruList.Remove(node);
                    _lruList.AddFirst(node);

                    results = node.Value.Results;
                    includesNeighbours = node.Value.IncludesNeighbours;
                    cachedAtUtc = node.Value.CachedAtUtc;
                    return true;
                }

                results = [];
                includesNeighbours = false;
                cachedAtUtc = default;
                return false;
            }
        }

        public void Set(ulong boxelId, List<SpanshSystemSearchResult> results, bool includesNeighbours, DateTime? cachedAtUtc = null)
        {
            DateTime timestamp = cachedAtUtc ?? DateTime.UtcNow;
            lock (_lock)
            {
                if (_map.TryGetValue(boxelId, out var existingNode))
                {
                    _totalStars += results.Count - existingNode.Value.Results.Count;
                    existingNode.Value = new CacheEntry(boxelId, results, includesNeighbours, timestamp);
                    _lruList.Remove(existingNode);
                    _lruList.AddFirst(existingNode);
                    TrimToBudget(keepCount: 1);
                    return;
                }

                // Make room for the new entry; evicts least recently used first
                TrimToBudget(keepCount: 0, incomingStars: results.Count, incomingEntries: 1);
                _totalStars += results.Count;

                var newNode = new LinkedListNode<CacheEntry>(
                    new CacheEntry(boxelId, results, includesNeighbours, timestamp));
                _lruList.AddFirst(newNode);
                _map[boxelId] = newNode;
            }
        }

        /// <summary>Evicts oldest entries until the entry and star budgets hold. The newest keepCount entries are never evicted,
        /// so a single boxel larger than the star budget is still cached.</summary>
        private void TrimToBudget(int keepCount, int incomingStars = 0, int incomingEntries = 0)
        {
            while (_lruList.Count > keepCount
                   && _lruList.Last is { } oldest
                   && (_map.Count + incomingEntries > maxEntries || _totalStars + incomingStars > maxStars))
            {
                _totalStars -= oldest.Value.Results.Count;
                _map.Remove(oldest.Value.BoxelId);
                _lruList.RemoveLast();
            }
        }

        /// <summary>Total stars currently held (roughly 140 bytes each).</summary>
        public int TotalStars
        {
            get { lock (_lock) { return _totalStars; } }
        }

        public List<(ulong BoxelId, List<SpanshSystemSearchResult> Results, bool IncludesNeighbours, DateTime CachedAtUtc)> GetAllEntriesOldestFirst()
        {
            lock (_lock)
            {
                var list = new List<(ulong, List<SpanshSystemSearchResult>, bool, DateTime)>(_lruList.Count);
                for (var node = _lruList.Last; node is not null; node = node.Previous)
                {
                    list.Add((node.Value.BoxelId, node.Value.Results, node.Value.IncludesNeighbours, node.Value.CachedAtUtc));
                }
                return list;
            }
        }

        public int Count
        {
            get
            {
                lock (_lock)
                {
                    return _map.Count;
                }
            }
        }

        public bool Remove(ulong boxelId)
        {
            lock (_lock)
            {
                if (_map.TryGetValue(boxelId, out var node))
                {
                    _totalStars -= node.Value.Results.Count;
                    _lruList.Remove(node);
                    _map.Remove(boxelId);
                    return true;
                }
                return false;
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _map.Clear();
                _lruList.Clear();
                _totalStars = 0;
            }
        }
    }
}