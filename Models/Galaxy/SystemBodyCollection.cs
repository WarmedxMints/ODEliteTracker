using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace ODEliteTracker.Models.Galaxy
{
    /// <summary>
    /// The bodies of a system by their ID, in the order they were found. They can be read while another thread adds more,
    /// as the UI reads them while the journal and the APIs are adding to them.
    /// Nothing is ever taken out, so reading only has to stop at the number there were when it started, and needs no copy.
    /// </summary>
    public sealed class SystemBodyCollection : IReadOnlyDictionary<int, SystemBody>
    {
        private readonly Dictionary<int, SystemBody> byId = [];
        private KeyValuePair<int, SystemBody>[] items = [];
        private int count;

        public int Count => Volatile.Read(ref count);
        public IEnumerable<int> Keys => this.Select(x => x.Key);
        public IEnumerable<SystemBody> Values => this.Select(x => x.Value);
        public SystemBody this[int id] => TryGetValue(id, out var body) ? body : throw new KeyNotFoundException($"There is no body {id}");

        public bool TryAdd(int id, SystemBody body)
        {
            lock (byId)
            {
                if (!byId.TryAdd(id, body))
                    return false;

                if (count == items.Length)
                {
                    var larger = new KeyValuePair<int, SystemBody>[Math.Max(4, count * 2)];
                    Array.Copy(items, larger, count);
                    Volatile.Write(ref items, larger);
                }

                items[count] = new(id, body);
                //Last, so that nobody looks at a place before it has been filled
                Volatile.Write(ref count, count + 1);
                return true;
            }
        }

        public bool ContainsKey(int id)
        {
            lock (byId)
                return byId.ContainsKey(id);
        }

        public bool TryGetValue(int id, [MaybeNullWhen(false)] out SystemBody body)
        {
            lock (byId)
                return byId.TryGetValue(id, out body);
        }

        public IEnumerator<KeyValuePair<int, SystemBody>> GetEnumerator()
        {
            //The number first, as the array can only be the same or larger by the time it is read
            var found = Volatile.Read(ref count);
            var array = Volatile.Read(ref items);

            for (var i = 0; i < found; i++)
                yield return array[i];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
