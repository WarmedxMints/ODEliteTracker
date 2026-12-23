using System.Collections.ObjectModel;

namespace ODEliteTracker.Extensions
{
    public static class RowExtensions
    {
        /// <summary>
        /// Makes the rows match a list by moving, adding and removing only the ones that need it.
        /// Rows that stay are not redrawn, unlike clearing and filling the collection again.
        /// Needs to be called on the UI thread if the collection is on screen.
        /// </summary>
        public static void MatchTo<TRow, TWanted, TKey>(this ObservableCollection<TRow> rows,
                                                        IReadOnlyList<TWanted> wanted,
                                                        Func<TRow, TKey> rowKey,
                                                        Func<TWanted, TKey> wantedKey,
                                                        Func<TWanted, TRow> create) where TKey : notnull
        {
            var keys = wanted.Select(wantedKey).ToHashSet();

            for (var i = rows.Count - 1; i >= 0; i--)
            {
                if (!keys.Contains(rowKey(rows[i])))
                    rows.RemoveAt(i);
            }

            for (var i = 0; i < wanted.Count; i++)
            {
                var key = wantedKey(wanted[i]);
                var from = i;
                while (from < rows.Count && !rowKey(rows[from]).Equals(key))
                    from++;

                if (from == rows.Count)
                    rows.Insert(i, create(wanted[i]));
                else if (from != i)
                    rows.Move(from, i);
            }
        }
    }
}
