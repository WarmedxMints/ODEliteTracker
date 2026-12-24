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
    public enum BodyCountBinding
    {
        Unsold,
        Sold,
        Lost
    }
    /// <summary>
    /// Interaction logic for SystemBodyStateView.xaml
    /// </summary>
    public partial class SystemBodyStateView : UserControl
    {
        private readonly DispatcherTimer _filterTimer;
        public ICommand ExportSystemListCommand { get; }
        public SystemBodyStateView()
        {
            InitializeComponent();
            Loaded += SystemBodyStateView_Loaded;

            _filterTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _filterTimer.Tick += FilterTimer_Tick;

            ExportSystemListCommand = new ODRelayCommand<bool>(ExportSystemList, (_) => SystemsList.Items.Count > 0);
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

        private void FilterTimer_Tick(object? sender, EventArgs e)
        {
            _filterTimer.Stop();
            var view = CollectionViewSource.GetDefaultView(SystemsList.ItemsSource);
            if (view != null && view.CanFilter)
            {
                view.Filter = SearchFilter;
                view.Refresh();
            }
        }

        private void SystemBodyStateView_Loaded(object sender, RoutedEventArgs e)
        {
            SystemsList.Items.Filter = SearchFilter;

            string bindingName = BodyCountBinding switch
            {
                BodyCountBinding.Sold => nameof(StarSystemVM.SoldBodyCount),
                BodyCountBinding.Lost => nameof(StarSystemVM.LostBodyCount),
                _ => nameof(StarSystemVM.UnsoldBodyCount),
            };

            Binding valueBinding = new(bindingName)
            {
                Mode = BindingMode.OneWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            };

            CountColumn.Binding = valueBinding;
        }

        private void FilterTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _filterTimer.Stop();
            _filterTimer.Start();
        }

        public ObservableCollection<StarSystemVM> StarSystems
        {
            get { return (ObservableCollection<StarSystemVM>)GetValue(StarSystemsProperty); }
            set { SetValue(StarSystemsProperty, value); }
        }
        // Using a DependencyProperty as the backing store for StarSystems.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty StarSystemsProperty =
            DependencyProperty.Register(nameof(StarSystems), typeof(ObservableCollection<StarSystemVM>), typeof(SystemBodyStateView), new PropertyMetadata(null));

        public StarSystemVM SelectedSystem
        {
            get { return (StarSystemVM)GetValue(SelectedSystemProperty); }
            set { SetValue(SelectedSystemProperty, value); }
        }
        // Using a DependencyProperty as the backing store for SelectedSystem.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty SelectedSystemProperty =
            DependencyProperty.Register(nameof(SelectedSystem), typeof(StarSystemVM), typeof(SystemBodyStateView), new PropertyMetadata(null));

        public Predicate<object> BodiesFilter
        {
            get => (Predicate<object>)GetValue(BodiesFilterProperty);
            set => SetValue(BodiesFilterProperty, value);
        }

        public static readonly DependencyProperty BodiesFilterProperty =
                                       DependencyProperty.Register(
                                           nameof(BodiesFilter),
                                           typeof(Predicate<object>),
                                           typeof(SystemBodyStateView),
                                           new PropertyMetadata(NonBodiesFilter));

        public List<SortDescription> ItemsSortDescriptions
        {
            get => (List<SortDescription>)GetValue(ItemsSortDescriptionsProperty);
            set => SetValue(ItemsSortDescriptionsProperty, value);
        }
        public static readonly DependencyProperty ItemsSortDescriptionsProperty =
                                        DependencyProperty.Register(
                                            nameof(ItemsSortDescriptions),
                                            typeof(IEnumerable<SortDescription>),
                                            typeof(SystemBodyStateView),
                                            new PropertyMetadata(BodyIdSortDescription));
        public static IEnumerable<SortDescription> BodyIdSortDescription =>
        [
            new SortDescription(nameof(SystemBodyVM.BodyID), ListSortDirection.Ascending)
        ];


        public BodyCountBinding BodyCountBinding
        {
            get { return (BodyCountBinding)GetValue(BodyCountBidingProperty); }
            set { SetValue(BodyCountBidingProperty, value); }
        }

        // Using a DependencyProperty as the backing store for BodyCountBinding.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty BodyCountBidingProperty =
            DependencyProperty.Register(nameof(BodyCountBinding), typeof(BodyCountBinding), typeof(SystemBodyStateView), new PropertyMetadata(BodyCountBinding.Unsold));


        public BodyGridValueBinding BodyGridValueBinding
        {
            get { return (BodyGridValueBinding)GetValue(BodyGridValueBindingProperty); }
            set { SetValue(BodyGridValueBindingProperty, value); }
        }
        // Using a DependencyProperty as the backing store for BodyGridValueBinding.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty BodyGridValueBindingProperty =
            DependencyProperty.Register(nameof(BodyGridValueBinding), typeof(BodyGridValueBinding), typeof(SystemBodyStateView), new PropertyMetadata(BodyGridValueBinding.CommanderValue));

        public GridLength LeftColumnLength
        {
            get { return (GridLength)GetValue(LeftColumnLengthProperty); }
            set { SetValue(LeftColumnLengthProperty, value); }
        }
        // Using a DependencyProperty as the backing store for LeftColumnLength.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty LeftColumnLengthProperty =
            DependencyProperty.Register(nameof(LeftColumnLength), typeof(GridLength), typeof(SystemBodyStateView), new PropertyMetadata(new GridLength(1, GridUnitType.Star)));

        public GridLength RightColumnLength
        {
            get { return (GridLength)GetValue(RightColumnLengthProperty); }
            set { SetValue(RightColumnLengthProperty, value); }
        }
        // Using a DependencyProperty as the backing store for RightColumnLength.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty RightColumnLengthProperty =
            DependencyProperty.Register(nameof(RightColumnLength), typeof(GridLength), typeof(SystemBodyStateView), new PropertyMetadata(new GridLength(1, GridUnitType.Star)));

        public ICommand OpenSpanshCommand
        {
            get { return (ICommand)GetValue(OpenSpanshCommandProperty); }
            set { SetValue(OpenSpanshCommandProperty, value); }
        }

        // Using a DependencyProperty as the backing store for OpenSpanshCommand.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty OpenSpanshCommandProperty =
            DependencyProperty.Register(nameof(OpenSpanshCommand), typeof(ICommand), typeof(SystemBodyStateView), new PropertyMetadata());

        public ICommand CopyToClipboardCommand
        {
            get { return (ICommand)GetValue(CopyToClipboardCommandProperty); }
            set { SetValue(CopyToClipboardCommandProperty, value); }
        }

        // Using a DependencyProperty as the backing store for CopyToClipboardCommand.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty CopyToClipboardCommandProperty =
            DependencyProperty.Register(nameof(CopyToClipboardCommand), typeof(ICommand), typeof(SystemBodyStateView), new PropertyMetadata());


        public static Predicate<object?> NonBodiesFilter => obj =>
        {
            if (obj == null)
                return false;

            if (obj is not SystemBodyVM vm)
                return false;

            if (vm.IsNonBody)
                return false;

            if (vm.IsApiBody)
                return false;
            return true;
        };

        public Predicate<object?> SearchFilter => obj =>
        {
            if (obj == null)
                return false;

            if (obj is not StarSystemVM vm)
                return false;

            if (string.IsNullOrEmpty(FilterTextBox.Text))
                return true;

            return vm.Name.Contains(FilterTextBox.Text, StringComparison.InvariantCultureIgnoreCase);
        };

        private void ResetCartoValueClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is ExplorationViewModel vm)
            {
                var mb = ODDialogService.ShowWithOwner(Window.GetWindow(this), Loc.Get("Reset Carto Value?"), Loc.Get("Reset : Resets Carto Value to 0\nRestore : Restores Carto Value"), MessageBoxButton.YesNoCancel, Loc.Get("Reset"), Loc.Get("Restore"));

                switch (mb)
                {
                    case MessageBoxResult.Yes:
                        vm.SetIgnoredCartoDate(DateTime.UtcNow);
                        break;
                    case MessageBoxResult.No:
                        vm.SetIgnoredCartoDate(DateTime.MinValue);
                        break;
                }
            }
        }
    }
}