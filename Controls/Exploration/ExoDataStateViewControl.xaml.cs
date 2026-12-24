using ODEliteTracker.Localisation;
using ODEliteTracker.ViewModels;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODMVVM.Commands;
using ODMVVM.Services.MessageBox;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for ExoDataStateViewControl.xaml
    /// </summary>
    public partial class ExoDataStateViewControl : UserControl
    {
        private readonly DispatcherTimer _filterTimer;
        public ICommand ExportSystemListCommand { get; }
        public ExoDataStateViewControl()
        {
            InitializeComponent();

            _filterTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _filterTimer.Tick += FilterTimer_Tick;
            ExportSystemListCommand = new ODRelayCommand<bool>(ExportSystemList, (_) => SystemsList.Items.Count > 0);
        }

        public CollectionViewSource FilteredSystems
        {
            get { return (CollectionViewSource)GetValue(FilteredSystemsProperty); }
            set { SetValue(FilteredSystemsProperty, value); }
        }

        // Using a DependencyProperty as the backing store for FilteredSystems.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty FilteredSystemsProperty =
            DependencyProperty.Register(nameof(FilteredSystems), typeof(CollectionViewSource), typeof(ExoDataStateViewControl), new PropertyMetadata(null));



        public CollectionViewSource FilteredBodies
        {
            get { return (CollectionViewSource)GetValue(FilteredBodiesProperty); }
            set { SetValue(FilteredBodiesProperty, value); }
        }

        // Using a DependencyProperty as the backing store for FilteredBodies.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty FilteredBodiesProperty =
            DependencyProperty.Register(nameof(FilteredBodies), typeof(CollectionViewSource), typeof(ExoDataStateViewControl), new PropertyMetadata(null));


        public ObservableCollection<StarSystemVM> StarSystems
        {
            get { return (ObservableCollection<StarSystemVM>)GetValue(StarSystemsProperty); }
            set { SetValue(StarSystemsProperty, value); }
        }
        // Using a DependencyProperty as the backing store for StarSystems.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty StarSystemsProperty =
            DependencyProperty.Register(nameof(StarSystems), typeof(ObservableCollection<StarSystemVM>), typeof(ExoDataStateViewControl), new PropertyMetadata(null, OnSystemsChanged));

        private static void OnSystemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ExoDataStateViewControl control && e.NewValue is ObservableCollection<StarSystemVM> starSystems)
            {
                control.FilteredSystems = new CollectionViewSource
                {
                    Source = starSystems,
                    IsLiveSortingRequested = true,
                    IsLiveFilteringRequested = true
                };
                control.FilteredSystems.Filter += control.ViewSourceFilter;
                control.FilteredBodies?.View?.Refresh();
            }
        }

        public StarSystemVM SelectedSystem
        {
            get { return (StarSystemVM)GetValue(SelectedSystemProperty); }
            set { SetValue(SelectedSystemProperty, value); }
        }
        // Using a DependencyProperty as the backing store for SelectedSystem.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty SelectedSystemProperty =
            DependencyProperty.Register(nameof(SelectedSystem), typeof(StarSystemVM), typeof(ExoDataStateViewControl), new PropertyMetadata(null, OnStarSystemChanged));

        private static void OnStarSystemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ExoDataStateViewControl control)
                control.UpdateBodies();
        }

        private void UpdateBodies()
        {
            if (SelectedSystem is not StarSystemVM vm || (SystemFilter != null && !SystemFilter.Invoke(vm)))
            {
                if (FilteredBodies != null)
                {
                    FilteredBodies.Source = null;
                    FilteredBodies.View?.Refresh();
                }
                return;
            }

            FilteredBodies = new CollectionViewSource
            {
                Source = vm.Bodies,
            };
            FilteredBodies.SortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.BodyID), ListSortDirection.Ascending));
            FilteredBodies.LiveSortingProperties.Add(nameof(SystemBodyVM.BodyID));
            FilteredBodies.IsLiveSortingRequested = true;
            FilteredBodies.IsLiveFilteringRequested = true;
            FilteredBodies.Filter += DefaultBodiesFilter;
            FilteredBodies.View.Refresh();
        }

        public Predicate<object> SystemFilter
        {
            get { return (Predicate<object>)GetValue(SystemFilterProperty); }
            set { SetValue(SystemFilterProperty, value); }
        }
        // Using a DependencyProperty as the backing store for SystemFilter.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty SystemFilterProperty =
            DependencyProperty.Register(nameof(SystemFilter), typeof(Predicate<object>), typeof(ExoDataStateViewControl), new PropertyMetadata(null, OnSystemFilterChanged));

        private static void OnSystemFilterChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ExoDataStateViewControl control)
            {
                control.FilteredSystems?.View?.Refresh();
                control.UpdateBodies();
            }
        }

        public Predicate<object> BodiesFilter
        {
            get { return (Predicate<object>)GetValue(BodiesFilterProperty); }
            set { SetValue(BodiesFilterProperty, value); }
        }

        // Using a DependencyProperty as the backing store for BodiesFilter.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty BodiesFilterProperty =
            DependencyProperty.Register(nameof(BodiesFilter), typeof(Predicate<object>), typeof(ExoDataStateViewControl), new PropertyMetadata(null, OnBodiesFilterChanged));

        private static void OnBodiesFilterChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ExoDataStateViewControl control)
                control.FilteredBodies?.View?.Refresh();
        }

        public Predicate<object> OrganicFilter
        {
            get { return (Predicate<object>)GetValue(OrganicFilterProperty); }
            set { SetValue(OrganicFilterProperty, value); }
        }

        // Using a DependencyProperty as the backing store for OrganicFilter.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty OrganicFilterProperty =
            DependencyProperty.Register(nameof(OrganicFilter), typeof(Predicate<object>), typeof(ExoDataStateViewControl), new PropertyMetadata(null));


        public GridLength LeftColumnLength
        {
            get { return (GridLength)GetValue(LeftColumnLengthProperty); }
            set { SetValue(LeftColumnLengthProperty, value); }
        }
        // Using a DependencyProperty as the backing store for LeftColumnLength.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty LeftColumnLengthProperty =
            DependencyProperty.Register(nameof(LeftColumnLength), typeof(GridLength), typeof(ExoDataStateViewControl), new PropertyMetadata(new GridLength(1, GridUnitType.Star)));

        public GridLength RightColumnLength
        {
            get { return (GridLength)GetValue(RightColumnLengthProperty); }
            set { SetValue(RightColumnLengthProperty, value); }
        }
        // Using a DependencyProperty as the backing store for RightColumnLength.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty RightColumnLengthProperty =
            DependencyProperty.Register(nameof(RightColumnLength), typeof(GridLength), typeof(ExoDataStateViewControl), new PropertyMetadata(new GridLength(1, GridUnitType.Star)));

        public ICommand OpenSpanshCommand
        {
            get { return (ICommand)GetValue(OpenSpanshCommandProperty); }
            set { SetValue(OpenSpanshCommandProperty, value); }
        }
        // Using a DependencyProperty as the backing store for OpenSpanshCommand.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty OpenSpanshCommandProperty =
            DependencyProperty.Register(nameof(OpenSpanshCommand), typeof(ICommand), typeof(ExoDataStateViewControl), new PropertyMetadata());

        public ICommand CopyToClipboardCommand
        {
            get { return (ICommand)GetValue(CopyToClipboardCommandProperty); }
            set { SetValue(CopyToClipboardCommandProperty, value); }
        }
        // Using a DependencyProperty as the backing store for CopyToClipboardCommand.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty CopyToClipboardCommandProperty =
            DependencyProperty.Register(nameof(CopyToClipboardCommand), typeof(ICommand), typeof(ExoDataStateViewControl), new PropertyMetadata());

        private void ViewSourceFilter(object sender, FilterEventArgs e)
        {
            if (e.Item is not StarSystemVM vm)
            {
                e.Accepted = false;
                return;
            }

            if (!string.IsNullOrEmpty(FilterTextBox.Text)
                && !vm.Name.Contains(FilterTextBox.Text, StringComparison.InvariantCultureIgnoreCase))
            {
                e.Accepted = false;
                return;
            }

            if (SystemFilter != null)
            {
                e.Accepted = SystemFilter.Invoke(vm);
                return;
            }
            e.Accepted = true;
        }

        private void DefaultBodiesFilter(object sender, FilterEventArgs e)
        {
            if (e.Item is not SystemBodyVM vm)
            {
                e.Accepted = false;
                return;
            }
            if (vm.BiologicalSignals == 0)
            {
                e.Accepted = false;
                return;
            }

            if (BodiesFilter != null)
            {
                e.Accepted = BodiesFilter.Invoke(vm);
                return;
            }

            e.Accepted = vm.HasUnsoldExo;
        }

        private void FilterTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _filterTimer.Stop();
            _filterTimer.Start();
        }

        private void FilterTimer_Tick(object? sender, EventArgs e)
        {
            _filterTimer.Stop();
            FilteredSystems?.View.Refresh();
        }
        private void ExportSystemList(bool clipboard)
        {
            var sb = new StringBuilder();

            foreach (var item in SystemsList.Items)
            {
                if (item is not StarSystemVM vm)
                    continue;

                sb.AppendLine(vm.Name);
            }

            if (clipboard)
            {
                ODMVVM.Helpers.OperatingSystem.SetStringToClipboard(sb.ToString());
                if (DataContext is ExplorationViewModel vm)
                {
                    var text = SystemsList.Items.Count == 1 ? Loc.Get("Name") : Loc.Get("Names");
                    vm.ShowClipboardNotificaitonWithoutCopy(Loc.Format($"{SystemsList.Items.Count:N0} System {text}"));
                }
                return;
            }

            Microsoft.Win32.SaveFileDialog sfd = new()
            {
                Filter = $"{Loc.Get("Text files")}|*.txt",
                AddExtension = true,
                DefaultExt = ".txt",
                CheckPathExists = true
            };

            if (sfd.ShowDialog() == true)
            {
                try
                {
                    string selectedPath = sfd.FileName;
                    File.WriteAllText(selectedPath, sb.ToString());
                }
                catch (Exception ex)
                {
                    ODDialogService.ShowWithOwner(Window.GetWindow(this), Loc.Get("Error writing file"), ex.Message);
                }
            }
        }

        private void ResetExoValueClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is ExplorationViewModel vm)
            {
                var mb = ODDialogService.ShowWithOwner(Window.GetWindow(this), Loc.Get("Reset Exo Value?"), Loc.Get("Reset : Resets Exo Value to 0\nRestore : Restores Exo Value"), MessageBoxButton.YesNoCancel, Loc.Get("Reset"), Loc.Get("Restore"));

                switch (mb)
                {
                    case MessageBoxResult.Yes:
                        vm.SetIgnoredExoDate(DateTime.UtcNow);
                        if (FilteredBodies != null)
                            FilteredBodies.Source = null;
                        break;
                    case MessageBoxResult.No:
                        vm.SetIgnoredExoDate(DateTime.MinValue);
                        break;
                }
            }
        }
    }
}