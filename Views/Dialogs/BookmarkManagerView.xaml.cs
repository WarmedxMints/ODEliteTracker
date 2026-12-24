using ODEliteTracker.Localisation;
using ODEliteTracker.ViewModels;
using ODMVVM.Services.MessageBox;
using ODMVVM.Views;
using System.Windows;

namespace ODEliteTracker.Views.Dialogs
{
    /// <summary>
    /// Interaction logic for BookmarkManagerView.xaml
    /// </summary>
    public partial class BookmarkManagerView : ODWindowBase
    {
        public BookmarkManagerView()
        {
            SetAsToolWindow();
            InitializeComponent();
            Loaded += BookmarkManagerView_Loaded;
            Closing += BookmarkManagerView_Closing;
        }

        private void BookmarkManagerView_Loaded(object sender, RoutedEventArgs e)
        {
            if (DataContext is BookmarkManagerViewModel model)
            {
                model.OnDataChanged.Subscribe(OnBookMarkDataChanged);
            }
        }

        private void BookmarkManagerView_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (DataContext is BookmarkManagerViewModel model)
            {
                model.OnDataChanged.Unsubscribe(OnBookMarkDataChanged);
            }
        }

        private async void OnBookMarkDataChanged(object? sender, EventArgs e)
        {
            if (sender is not BookmarkManagerViewModel vm)
                return;

            var result = ODDialogService.ShowWithOwner(null, Loc.Get("Unsaved Bookmarks"), Loc.Get("You have unsaved bookmark changes\nWould you like to save?"), MessageBoxButton.YesNo);

            if (result == MessageBoxResult.Yes)
            {
                await vm.SaveBookmarksCommand.ExecuteAsync();
            }
        }
    }
}