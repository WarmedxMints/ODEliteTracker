using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels;
using ODEliteTracker.Views.Dialogs;
using System.Windows;

namespace ODEliteTracker.Services
{
    public static class EliteTrackerDialogService
    {
        public static void ShowBookmarkManager(Window? owner,
                                               BookmarkManagerViewModel vm)
        {           
            var view = new BookmarkManagerView()
            {
                Owner = owner,
                DataContext = vm,
            };

            view.ShowDialog();
        }
    }
}
