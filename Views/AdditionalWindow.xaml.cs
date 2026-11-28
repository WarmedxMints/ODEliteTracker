using ODEliteTracker.ViewModels;
using ODMVVM.Views;
using System.Windows;

namespace ODEliteTracker.Views
{
    /// <summary>
    /// Interaction logic for AdditionalWindow.xaml
    /// </summary>
    public partial class AdditionalWindow : ODWindowBase
    {
        private bool loaded;

        public AdditionalWindow()
        {
            InitializeComponent();
            Loaded += MainWindow_Loaded;
        }

        private async void MainWindow_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            if (DataContext is AdditionalWindowViewModel viewModel)
            {
                WindowState = viewModel.WindowPosition.State;
                viewModel.WindowPositionReset.Subscribe(OnWindowPosReset);
                viewModel.CloseWindow.Subscribe((_, _) => Close());
                base.WindowBase_Loaded(sender, e);
            }

            loaded = true;
        }

        private void OnWindowPosReset(object? sender, EventArgs e)
        {
            WindowState = WindowState.Normal;
        }

        protected override void StateChangeRaised(object? sender, EventArgs e)
        {
            if (loaded && DataContext is AdditionalWindowViewModel vm)
            {
                vm.WindowPosition.State = WindowState;
            }
            base.StateChangeRaised(sender, e);
        }
    }
}
