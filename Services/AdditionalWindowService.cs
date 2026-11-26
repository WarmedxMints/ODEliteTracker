using ODEliteTracker.Models.CustomClasses;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels;
using ODEliteTracker.Views;
using ODMVVM.Commands;
using ODMVVM.Extensions;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Windows.Input;
//TODO COlonisation save
namespace ODEliteTracker.Services
{
    public sealed class AdditionalWindowService
    {
        private readonly ISharedInstancePool _pool;
        private readonly Func<AdditionalWindowViewModel> getWindowViewModel;

        public AdditionalWindowService(ISharedInstancePool pool, Func<AdditionalWindowViewModel> getWindowViewModel)
        {
            _pool = pool;
            this.getWindowViewModel = getWindowViewModel;
            OpenAdditionalWindowCommand = new ODRelayCommand<Type>(OpenWindow, CanOpenWindow);
        }

        private bool CanOpenWindow(Type type)
        {
            return OpenWindows.FirstOrDefault(x => type == x.ViewModel?.GetType()) == null;
        }

        public ICommand OpenAdditionalWindowCommand { get; }
        public ODObservableCollection<AdditionalWindowViewModel> OpenWindows { get; } = [];
        public void OpenWindow<TViewModel>() where TViewModel : ODViewModel
        {
            var lease = _pool.Acquire<TViewModel>();

            var model = getWindowViewModel.Invoke();

            model.SetModel(lease.Instance);
            model.Disposing.Subscribe(OnModelClose);
            var window = new AdditionalWindow
            {
                DataContext = model
            };
            window.Closing += (s, e) =>
            {
                lease.Dispose();
                model.Dispose();
            };
            window.Show();
        }       

        public void OpenWindow(Type viewModel)
        {
            var lease = _pool.Acquire(viewModel);

            var model = getWindowViewModel.Invoke();
            model.Disposing.Subscribe(OnModelClose);
            model.SetModel((ODViewModel)lease.Instance);

            var window = new AdditionalWindow
            {
                DataContext = model
            };

            OpenWindows.AddItem(model);

            window.Closing += (s, e) =>
            {
                lease.Dispose();
                model.Dispose();
            };
            window.Show();
        }

        private void OnModelClose(object? sender, AdditionalWindowViewModel e)
        {
            e.Disposing.Unsubscribe(OnModelClose);
            OpenWindows.RemoveItem(e);
        }

        internal void CloseWindows()
        {
            for (int i = OpenWindows.Count - 1; i >= 0 ; i--)
            {
                OpenWindows[i]?.CloseWindow.Invoke(this, EventArgs.Empty);
            }
        }
    }
}
