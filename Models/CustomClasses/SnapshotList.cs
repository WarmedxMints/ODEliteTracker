using System.Collections;

namespace ODEliteTracker.Models.CustomClasses
{
    /// <summary>
    /// A short list that can be read while another thread changes it, such as the UI reading what the journal is adding to.
    /// Each change makes a new array, so anything part way through reading carries on with the one it started with.
    /// </summary>
    public sealed class SnapshotList<T> : IReadOnlyList<T>
    {
        private readonly object changing = new();
        private volatile T[] items = [];

        public int Count => items.Length;
        public T this[int index] => items[index];

        public void Add(T item)
        {
            lock (changing)
                items = [.. items, item];
        }

        public bool Remove(T item)
        {
            lock (changing)
            {
                var index = Array.IndexOf(items, item);

                if (index < 0)
                    return false;

                items = [.. items[..index], .. items[(index + 1)..]];
                return true;
            }
        }

        public int RemoveAll(Predicate<T> match)
        {
            lock (changing)
            {
                var before = items.Length;
                items = Array.FindAll(items, x => !match(x));
                return before - items.Length;
            }
        }

        public bool Exists(Predicate<T> match) => Array.Exists(items, match);

        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)items).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
