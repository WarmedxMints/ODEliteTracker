using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for ExoBodiesGrid.xaml
    /// </summary>
    public partial class ExoBodiesGrid : UserControl
    {
        private readonly CollectionViewSource bioBodiesCvs;
        private readonly DependencyPropertyDescriptor _viewDescriptor;
        private ICollectionView? _trackedView;
        public ExoBodiesGrid()
        {
            InitializeComponent();
            bioBodiesCvs = (CollectionViewSource)TryFindResource("BioBodies");
            _viewDescriptor = DependencyPropertyDescriptor.FromProperty(
            CollectionViewSource.ViewProperty, typeof(CollectionViewSource));
            _viewDescriptor.AddValueChanged(bioBodiesCvs, OnCvsViewChanged);
            Loaded += (s, e) => ApplyFilterAndSorting();
            Unloaded += OnUnloaded;
        }

        public StarSystemVM StarSystem
        {
            get { return (StarSystemVM)GetValue(StarSystemProperty); }
            set { SetValue(StarSystemProperty, value); }
        }

        // Using a DependencyProperty as the backing store for StarSystem.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty StarSystemProperty =
            DependencyProperty.Register(nameof(StarSystem), typeof(StarSystemVM), typeof(ExoBodiesGrid), new PropertyMetadata(null));

        public SystemBodyVM SelectedBody
        {
            get { return (SystemBodyVM)GetValue(SelectedBodyProperty); }
            set { SetValue(SelectedBodyProperty, value); }
        }

        // Using a DependencyProperty as the backing store for SelectedBody.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty SelectedBodyProperty =
            DependencyProperty.Register(nameof(SelectedBody), typeof(SystemBodyVM), typeof(ExoBodiesGrid), new PropertyMetadata(null, OnBodyChanged));

        private static void OnBodyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ExoBodiesGrid grid && e.NewValue is SystemBodyVM vm)
            {
                grid.ScrollBodyIntoView(vm);
            }
        }

        private void ScrollBodyIntoView(SystemBodyVM vm)
        {
            // Realise the row (it may be virtualised) and get it roughly on screen
            BodiesGrid.ScrollIntoView(vm);

            // Row details (and the nested genus grid) are measured after this point,
            // so wait for layout to settle, then bring the whole row - details included - into view
            Dispatcher.InvokeAsync(() =>
            {
                if (!ReferenceEquals(SelectedBody, vm))
                    return;

                var row = BodiesGrid.ItemContainerGenerator.ContainerFromItem(vm) as DataGridRow;
                if (row == null)
                {
                    // Row was recycled/virtualised away while we waited - realise it again
                    BodiesGrid.ScrollIntoView(vm);
                    BodiesGrid.UpdateLayout();
                    row = BodiesGrid.ItemContainerGenerator.ContainerFromItem(vm) as DataGridRow;
                    if (row == null)
                        return;
                }

                row.UpdateLayout();
                row.BringIntoView(new Rect(0, 0, row.ActualWidth, row.ActualHeight));
            }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        private void OnCvsViewChanged(object? sender, EventArgs e)
        {
            if (_trackedView != null)
                _trackedView.CollectionChanged -= OnViewCollectionChanged;

            _trackedView = bioBodiesCvs.View;
            if (_trackedView == null)
                return;

            if (!_trackedView.IsEmpty)
            {
                OnCvsPopulated(_trackedView);
            }
            else
            {
                _trackedView.CollectionChanged += OnViewCollectionChanged;
            }
        }
        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            // Always detach DependencyPropertyDescriptor handlers to avoid memory leaks
            _viewDescriptor.RemoveValueChanged(bioBodiesCvs, OnCvsViewChanged);
            if (_trackedView != null)
                _trackedView.CollectionChanged -= OnViewCollectionChanged;
        }
        private void OnViewCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (_trackedView != null && !_trackedView.IsEmpty)
            {
                _trackedView.CollectionChanged -= OnViewCollectionChanged;
                OnCvsPopulated(_trackedView);
            }
        }
        private void OnCvsPopulated(ICollectionView view)
        {
            ApplyFilterAndSorting();
        }

        private void ApplyFilterAndSorting()
        {
            Application.Current.Dispatcher.InvokeAsync(async () =>
            {

                if (TryFindResource("BioBodies") is CollectionViewSource source)
                {
                    source.SortDescriptions.Clear();
                    source.SortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.BodyID), ListSortDirection.Ascending));
                    source.LiveSortingProperties.Clear();
                    source.LiveSortingProperties.Add(nameof(SystemBodyVM.BodyID));
                    source.LiveFilteringProperties.Clear();
                    source.LiveFilteringProperties.Add(nameof(SystemBodyVM.BiologicalSignals));
                    source.IsLiveFilteringRequested = true;
                    source.IsLiveSortingRequested = true;
                    source?.View?.Refresh();
                    if (SelectedBody != null)
                        ScrollBodyIntoView(SelectedBody);

                }
            }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        private void CollectionViewSource_Filter(object sender, FilterEventArgs e)
        {
            if (e.Item is not SystemBodyVM vm)
            {
                e.Accepted = false;
                return;
            }

            e.Accepted = vm.BiologicalSignals > 0;
        }
    }
}