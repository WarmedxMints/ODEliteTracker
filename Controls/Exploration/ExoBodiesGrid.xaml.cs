using ODEliteTracker.ViewModels.ModelViews.Galaxy;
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
        public ExoBodiesGrid()
        {
            InitializeComponent();
            Loaded += (s, e) =>
            {
                if (SelectedBody != null)
                    ScrollBodyIntoView(SelectedBody);
            };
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