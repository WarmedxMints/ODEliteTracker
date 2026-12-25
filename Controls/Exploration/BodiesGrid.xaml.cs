using ODEliteTracker.ViewModels;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODEliteTracker.WPFConverters;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace ODEliteTracker.Controls.Exploration
{
    public enum BodyGridValueBinding
    {
        MaxValue,
        CommanderValue
    }
    /// <summary>
    /// Interaction logic for BodiesGrid.xaml
    /// </summary>
    public partial class BodiesGrid : UserControl
    {
        private ExplorationViewModel? _currentVm;
        private readonly CollectionViewSource? collectionView;
        private readonly BodyDisplayOptionsToWidthConverter _widthConverter = new();
        /// <summary>The columns that have room to spare, with their usual width and the least their text fits in</summary>
        private readonly (DataGridColumn Column, double Usual, double Least)[] shrinkable;
        private bool columnsShrunk;
        private const double CellBorders = 6;
        private static IEnumerable<SortDescription> BodyIdSortDescription =>
        [
            new SortDescription(nameof(SystemBodyVM.BodyID), ListSortDirection.Ascending)
        ];

        public BodiesGrid()
        {
            InitializeComponent();
            BodiesDataGrid.Loaded += (s, e) => RaiseEvent(new RoutedEventArgs(DataGridLoadedEvent, s));
            BodiesDataGrid.Loaded += OnDataGridLoaded;
            BodiesDataGrid.Unloaded += (s, e) => RaiseEvent(new RoutedEventArgs(DataGridUnloadedEvent, s));

            shrinkable =
            [
                (TypeColumn, TypeColumn.Width.Value, 186),
                (AtmosphereColumn, AtmosphereColumn.Width.Value, 55),
                (TempColumn, TempColumn.Width.Value, 54),
                (PressureColumn, PressureColumn.Width.Value, 66),
                (DistanceColumn, DistanceColumn.Width.Value, 85),
                (ValueColumn, ValueColumn.Width.Value, 84),
            ];
            BodiesDataGrid.SizeChanged += (s, e) =>
            {
                if (e.WidthChanged)
                    FitColumns();
            };

            collectionView = TryFindResource("BodiesCVS") as CollectionViewSource;
            //Before the rows are made, as they are all made again if this changes afterwards
            SetValueBinding();
        }

        public static readonly DependencyProperty ItemsSortDescriptionsProperty =
                                        DependencyProperty.Register(
                                            nameof(ItemsSortDescriptions),
                                            typeof(IEnumerable<SortDescription>),
                                            typeof(BodiesGrid),
                                            new PropertyMetadata(BodyIdSortDescription, OnItemsSortDescriptionsChanged));
        public IEnumerable<SortDescription> ItemsSortDescriptions
        {
            get => (IEnumerable<SortDescription>)GetValue(ItemsSortDescriptionsProperty);
            set => SetValue(ItemsSortDescriptionsProperty, value);
        }

        public static readonly DependencyProperty ItemsFilterProperty =
                                        DependencyProperty.Register(
                                            nameof(ItemsFilter),
                                            typeof(Predicate<object>),
                                            typeof(BodiesGrid),
                                            new PropertyMetadata(null, (d, _) => ((BodiesGrid)d).RefreshGrid()));
        public Predicate<object> ItemsFilter
        {
            get => (Predicate<object>)GetValue(ItemsFilterProperty);
            set => SetValue(ItemsFilterProperty, value);
        }

        public static readonly RoutedEvent DataGridLoadedEvent =
                                                EventManager.RegisterRoutedEvent(
                                                    nameof(DataGridLoaded),
                                                    RoutingStrategy.Bubble,
                                                    typeof(RoutedEventHandler),
                                                    typeof(BodiesGrid));
        public event RoutedEventHandler DataGridLoaded
        {
            add => AddHandler(DataGridLoadedEvent, value);
            remove => RemoveHandler(DataGridLoadedEvent, value);
        }

        public static readonly RoutedEvent DataGridUnloadedEvent =
                                                EventManager.RegisterRoutedEvent(
                                                    nameof(DataGridUnloaded),
                                                    RoutingStrategy.Bubble,
                                                    typeof(RoutedEventHandler),
                                                    typeof(BodiesGrid));
        public event RoutedEventHandler DataGridUnloaded
        {
            add => AddHandler(DataGridUnloadedEvent, value);
            remove => RemoveHandler(DataGridUnloadedEvent, value);
        }

        public ObservableCollection<SystemBodyVM> Bodies
        {
            get { return (ObservableCollection<SystemBodyVM>)GetValue(BodiesProperty); }
            set { SetValue(BodiesProperty, value); }
        }
        // Using a DependencyProperty as the backing store for Bodies.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty BodiesProperty =
            DependencyProperty.Register(nameof(Bodies), typeof(ObservableCollection<SystemBodyVM>), typeof(BodiesGrid), new PropertyMetadata(null));

        public SystemBodyVM SelectedBody
        {
            get { return (SystemBodyVM)GetValue(SelectedBodyProperty); }
            set { SetValue(SelectedBodyProperty, value); }
        }
        // Using a DependencyProperty as the backing store for SelectedBody.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty SelectedBodyProperty =
            DependencyProperty.Register(nameof(SelectedBody), typeof(SystemBodyVM), typeof(BodiesGrid), new PropertyMetadata());

        public Style RowStyle
        {
            get { return (Style)GetValue(RowStyleProperty); }
            set { SetValue(RowStyleProperty, value); }
        }
        // Using a DependencyProperty as the backing store for RowStyle.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty RowStyleProperty =
            DependencyProperty.Register(nameof(RowStyle), typeof(Style), typeof(BodiesGrid), new PropertyMetadata());

        public Style CellStyle
        {
            get { return (Style)GetValue(CellStyleProperty); }
            set { SetValue(CellStyleProperty, value); }
        }
        // Using a DependencyProperty as the backing store for CellStyle.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty CellStyleProperty =
            DependencyProperty.Register(nameof(CellStyle), typeof(Style), typeof(BodiesGrid), new PropertyMetadata());

        public DataGridHeadersVisibility HeadersVisbility
        {
            get { return (DataGridHeadersVisibility)GetValue(HeadersVisbilityProperty); }
            set { SetValue(HeadersVisbilityProperty, value); }
        }
        // Using a DependencyProperty as the backing store for HeadersVisbility.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty HeadersVisbilityProperty =
            DependencyProperty.Register(nameof(HeadersVisbility), typeof(DataGridHeadersVisibility), typeof(BodiesGrid), new PropertyMetadata(DataGridHeadersVisibility.None));

        public DataGridGridLinesVisibility GridLineVisibilty
        {
            get { return (DataGridGridLinesVisibility)GetValue(GridLineVisibiltyProperty); }
            set { SetValue(GridLineVisibiltyProperty, value); }
        }
        // Using a DependencyProperty as the backing store for GridLineVisibilty.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty GridLineVisibiltyProperty =
            DependencyProperty.Register(nameof(GridLineVisibilty), typeof(DataGridGridLinesVisibility), typeof(BodiesGrid), new PropertyMetadata(DataGridGridLinesVisibility.None));

        public BodyGridValueBinding BodyGridValueBinding
        {
            get { return (BodyGridValueBinding)GetValue(BodyGridValueBindingProperty); }
            set { SetValue(BodyGridValueBindingProperty, value); }
        }
        // Using a DependencyProperty as the backing store for BodyGridValueBinding.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty BodyGridValueBindingProperty =
            DependencyProperty.Register(nameof(BodyGridValueBinding), typeof(BodyGridValueBinding), typeof(BodiesGrid), new PropertyMetadata(BodyGridValueBinding.MaxValue, (d, _) => ((BodiesGrid)d).SetValueBinding()));

        private void SetValueBinding()
        {
            string bindingName = BodyGridValueBinding switch
            {
                BodyGridValueBinding.CommanderValue => nameof(SystemBodyVM.CommanderValueString),
                _ => nameof(SystemBodyVM.ValueString),
            };

            Binding valueBinding = new(bindingName)
            {
                Mode = BindingMode.OneWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            };

            ValueColumn.Binding = valueBinding;
        }

        private void OnDataGridLoaded(object sender, RoutedEventArgs e)
        {
            ApplySortDescriptions();

            if (BodiesDataGrid.DataContext is ExplorationViewModel vm)
            {
                // Unsubscribe first to prevent duplicate handlers on reload
                if (_currentVm != null)
                    _currentVm.PropertyChanged -= ViewModel_PropertyChanged;

                _currentVm = vm;
                _currentVm.PropertyChanged += ViewModel_PropertyChanged;

                // Immediately recalculate width with the latest BodyDisplayOptions on reload
                UpdateInfoColumnWidth();
            }

            FitColumnsLater();
        }

        private void MyDataGrid_Unloaded(object? sender, RoutedEventArgs e)
        {
            if (_currentVm != null)
            {
                _currentVm.PropertyChanged -= ViewModel_PropertyChanged;
                _currentVm = null;
            }
        }

        public void RefreshGrid()
        {
            collectionView?.View?.Refresh();
        }

        public bool Contains(SystemBodyVM vm)
        {
            if (collectionView == null)
                return false;

            return collectionView.View?.Contains(vm) ?? false;
        }

        internal void ScrollIntoView(SystemBodyVM e)
        {
            BodiesDataGrid.UpdateLayout();
            BodiesDataGrid.Dispatcher.BeginInvoke(new Action(() =>
            {
                BodiesDataGrid.ScrollIntoView(e);
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private void CollectionViewSource_Filter(object sender, FilterEventArgs e)
        {
            //The filter can be asked for before the owner has set it
            e.Accepted = ItemsFilter?.Invoke(e.Item) ?? true;
        }

        private void ApplySortDescriptions()
        {
            if (collectionView == null || collectionView.SortDescriptions.SequenceEqual(ItemsSortDescriptions))
                return;

            using (collectionView.DeferRefresh())
            {
                collectionView.SortDescriptions.Clear();

                foreach (var sort in ItemsSortDescriptions)
                    collectionView.SortDescriptions.Add(sort);
            }
        }

        private static void OnItemsSortDescriptionsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is BodiesGrid control)
            {
                control.ApplySortDescriptions();
            }
        }



        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ExplorationViewModel.ExplorationViewContainer.BodyDisplayOptions))
            {
                UpdateInfoColumnWidth();
            }
        }

        private void UpdateInfoColumnWidth()
        {
            if (_currentVm == null)
                return;

            var newWidth = (DataGridLength)_widthConverter.Convert(
                _currentVm.ExplorationViewContainer.BodyDisplayOptions,
                typeof(DataGridLength),
                null,
                System.Globalization.CultureInfo.CurrentCulture);

            InfoColumn.Visibility = newWidth.Value > 0 ? Visibility.Visible : Visibility.Collapsed;

            if (newWidth.Value > 0)
                InfoColumn.Width = newWidth;

            FitColumnsLater();
        }

        //The columns are shown and hidden by bindings on the same change, and have to be measured first
        private void FitColumnsLater() => Dispatcher.BeginInvoke(FitColumns, System.Windows.Threading.DispatcherPriority.Loaded);

        /// <summary>
        /// Takes the spare room out of the columns when they don't all fit, such as in a portrait window.
        /// Left to itself the grid cuts off the last column, which is the value.
        /// </summary>
        private void FitColumns()
        {
            if (BodiesDataGrid.ActualWidth <= 0)
                return;

            var available = BodiesDataGrid.ActualWidth - BodiesDataGrid.CellsPanelHorizontalOffset - SystemParameters.VerticalScrollBarWidth - CellBorders;
            var others = BodiesDataGrid.Columns
                .Where(x => x.Visibility == Visibility.Visible && shrinkable.All(s => s.Column != x))
                //The name takes whatever is left, and the info column is as wide as its icons
                .Sum(x => x == NameColumn || double.IsNaN(x.Width.DesiredValue) ? x.MinWidth : x.Width.DesiredValue);

            var shown = shrinkable.Where(x => x.Column.Visibility == Visibility.Visible).ToList();
            var over = others + shown.Sum(x => x.Usual) - available;
            var spare = shown.Sum(x => x.Usual - x.Least);

            //Far too narrow for them even then, so it is left to the grid, which squeezes them all
            var shrink = over > 0 && over < spare + 40;

            if (!shrink && !columnsShrunk)
                return;

            columnsShrunk = shrink;
            var share = shrink && spare > 0 ? Math.Min(over / spare, 1) : 0;

            foreach (var (column, usual, least) in shown)
                column.Width = new DataGridLength(usual - (usual - least) * share);

            //Given what is left the name still pushes the value out, as the grid doesn't count the space before the first column
            NameColumn.Width = columnsShrunk
                ? new DataGridLength(Math.Max(NameColumn.MinWidth, available - others + NameColumn.MinWidth - shown.Sum(x => x.Column.Width.Value)))
                : new DataGridLength(1, DataGridLengthUnitType.Star);
        }
    }
}