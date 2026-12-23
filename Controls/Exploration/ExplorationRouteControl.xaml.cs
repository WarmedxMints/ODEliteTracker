using ODEliteTracker.ViewModels.ModelViews.Exploration;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Systems and bodies share one grid, so their rows need different styles
    /// </summary>
    public sealed class RouteRowStyleSelector : StyleSelector
    {
        public Style? System { get; set; }
        public Style? Body { get; set; }

        public override Style? SelectStyle(object item, DependencyObject container) => item is RouteRowVM { IsBody: true } ? Body : System;
    }

    /// <summary>
    /// Interaction logic for ExplorationRouteControl.xaml
    /// </summary>
    public partial class ExplorationRouteControl : UserControl
    {
        public ExplorationRouteControl()
        {
            InitializeComponent();
            //The value worth mapping may have been changed in the options
            Loaded += (_, _) => (DataContext as ExplorationViewContainer)?.UpdateRouteRows();
        }

        public Style DataGridHeadLeftStyle
        {
            get { return (Style)GetValue(DataGridHeadLeftStyleProperty); }
            set { SetValue(DataGridHeadLeftStyleProperty, value); }
        }

        // Using a DependencyProperty as the backing store for DataGridHeadLeftStyle.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty DataGridHeadLeftStyleProperty =
            DependencyProperty.Register(nameof(DataGridHeadLeftStyle), typeof(Style), typeof(ExplorationRouteControl)
                , new PropertyMetadata(Application.Current.TryFindResource("ExplorationDataGridHeaderLeft")));

        public Style DataGridHeaderCenter
        {
            get { return (Style)GetValue(DataGridHeaderCenterProperty); }
            set { SetValue(DataGridHeaderCenterProperty, value); }
        }

        // Using a DependencyProperty as the backing store for DataGridHeaderCenter.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty DataGridHeaderCenterProperty =
            DependencyProperty.Register(nameof(DataGridHeaderCenter), typeof(Style), typeof(ExplorationRouteControl)
                , new PropertyMetadata(Application.Current.TryFindResource("ExplorationDataGridHeaderCenter")));

    }
}