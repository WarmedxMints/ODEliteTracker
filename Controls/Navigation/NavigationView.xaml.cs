using ODEliteTracker.ViewModels;
using ODMVVM.Navigation;
using ODMVVM.Navigation.Controls;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace ODEliteTracker.Controls.Navigation
{
    /// <summary>
    /// Interaction logic for NavigationView.xaml
    /// </summary>
    public partial class NavigationView : ODNavigationView
    {
        private DoubleAnimation? _sidebarAnimation;
        public NavigationView()
        {
            DataContext = this;
            InitializeComponent();

        }

        public double ClosedWidth
        {
            get { return (double)GetValue(ClosedWidthProperty); }
            set { SetValue(ClosedWidthProperty, value); }
        }

        // Using a DependencyProperty as the backing store for ClosedWidth.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ClosedWidthProperty =
            DependencyProperty.Register(nameof(ClosedWidth), typeof(double), typeof(NavigationView), new PropertyMetadata(30d));

        public double OpenWidth
        {
            get { return (double)GetValue(OpenWidthProperty); }
            set { SetValue(OpenWidthProperty, value); }
        }

        // Using a DependencyProperty as the backing store for OpenWidth.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty OpenWidthProperty =
            DependencyProperty.Register(nameof(OpenWidth), typeof(double), typeof(NavigationView), new PropertyMetadata(300d));

        public bool IsExpanded
        {
            get { return (bool)GetValue(IsExpandedProperty); }
            set { SetValue(IsExpandedProperty, value); }
        }

        // Using a DependencyProperty as the backing store for IsExpanded.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty IsExpandedProperty =
            DependencyProperty.Register(nameof(IsExpanded), typeof(bool), typeof(NavigationView), new PropertyMetadata(false, On_IsExpanded_Changed));

        public double ExpandTime
        {
            get { return (double)GetValue(ExpandTimeProperty); }
            set { SetValue(ExpandTimeProperty, value); }
        }

        // Using a DependencyProperty as the backing store for ExpandTime.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ExpandTimeProperty =
            DependencyProperty.Register(nameof(ExpandTime), typeof(double), typeof(NavigationView), new PropertyMetadata(150d));


        private static void On_IsExpanded_Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not NavigationView view)
                return;

            view._sidebarAnimation?.BeginAnimation(WidthProperty, null);
            //var closedWidth = view.BtnsScrollViewer.ComputedVerticalScrollBarVisibility == Visibility.Visible ? view.ClosedWidth + 20 : view.ClosedWidth;
            var targetWidth = (bool)e.NewValue ? view.OpenWidth : view.ClosedWidth;
            view._sidebarAnimation = new DoubleAnimation(targetWidth, TimeSpan.FromMilliseconds(view.ExpandTime))
            {
                From = view.SidebarBorder.ActualWidth,
                To = targetWidth
            };
            view.SidebarBorder.BeginAnimation(WidthProperty, view._sidebarAnimation);
        }

        public override void AssignNavigation(IODNavigationService navigationService)
        {
            NavigationService = navigationService;
            NavigationService.CurrentViewChanged += NavigationService_CurrentViewChanged;
        }

        private void NavigationBtn_Click(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is Button btn && btn.DataContext is ODNavigationButton odBtn &&  odBtn.TargetView != null)
            {
                NavigateTo(odBtn.TargetView);
            }
        }

        private void ExpanderClick(object sender, RoutedEventArgs e)
        {
            IsExpanded = !IsExpanded;
        }

        private void OpenAddButtons(object sender, RoutedEventArgs e)
        {
            NavigateTo<ButtonAdderViewModel>();
        }
    }
}
