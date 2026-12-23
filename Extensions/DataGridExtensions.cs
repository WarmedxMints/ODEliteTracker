using System.ComponentModel;

namespace ODEliteTracker.Extensions
{
    public static class DataGridExtensions
    {
        public static ListSortDirection Reverse(this ListSortDirection sortDirection)
        {
            return sortDirection == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        }
    }
}