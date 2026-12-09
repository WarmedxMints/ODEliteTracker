using ODEliteTracker.ViewModels;
using ODMVVM.Views;

namespace ODEliteTracker.Views
{
    /// <summary>
    /// Interaction logic for LoaderWindow.xaml
    /// </summary>
    public partial class LoaderWindow : ODWindowBase
    {
        public bool IsSuccess { get; private set; }

        public LoaderWindow(LoaderViewModel model)
        {
            InitializeComponent();
            DataContext = model;
            Loaded += LoaderWindow_Loaded;
        }

        private void LoaderWindow_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            if (DataContext is LoaderViewModel viewModel)
            {
                viewModel.InitialiseComplete += OnInitialised;
            }
        }

        private void OnInitialised(object? sender, bool e)
        {
            IsSuccess = e;
            Close();
        }
    }
}
