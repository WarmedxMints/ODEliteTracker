using ODEliteTracker.ViewModels.ModelViews.Mining;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Mining
{
    /// <summary>
    /// Interaction logic for HotspotFinderControl.xaml
    /// </summary>
    public partial class HotspotFinderControl : UserControl
    {
        private HotspotFinderVM? finder;

        public HotspotFinderControl()
        {
            InitializeComponent();
            Loaded += (_, _) => Watch(DataContext as HotspotFinderVM);
            Unloaded += (_, _) => Watch(null);
            // Being loaded isn't enough, as that includes tabs which haven't been opened
            IsVisibleChanged += (_, _) => finder?.SetShown(IsVisible);
            DataContextChanged += (_, e) =>
            {
                if (IsLoaded)
                    Watch(e.NewValue as HotspotFinderVM);
            };
        }

        private void Watch(HotspotFinderVM? value)
        {
            if (finder != value)
            {
                if (finder is not null)
                {
                    finder.SetShown(false);
                    finder.PropertyChanged -= OnFinderChanged;
                }
                if (value is not null)
                    value.PropertyChanged += OnFinderChanged;
            }
            finder = value;
            ShowColumns();
            finder?.SetShown(IsVisible);
        }

        private void OnFinderChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(HotspotFinderVM.Rows))
                ShowColumns();
        }

        // Columns aren't in the visual tree, so they can't be bound to it
        private void ShowColumns()
        {
            if (finder is not { HasRows: true })
                return;

            PowerColumn.Visibility = finder.HasPowers ? Visibility.Visible : Visibility.Collapsed;
            SitesColumn.Visibility = finder.HasSites ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
