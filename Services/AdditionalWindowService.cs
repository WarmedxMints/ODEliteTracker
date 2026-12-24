using ODEliteTracker.Models.CustomClasses;
using ODEliteTracker.ViewModels;
using ODEliteTracker.Views;
using ODMVVM.Commands;
using ODMVVM.Extensions;
using ODMVVM.SharedInstance;
using System.Windows.Input;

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

        public ICommand OpenAdditionalWindowCommand { get; }
        public ODObservableCollection<AdditionalWindowViewModel> OpenWindows { get; } = [];

        private bool CanOpenWindow(Type type)
        {
            return OpenWindows.FirstOrDefault(x => type == x.ViewModel?.GetType()) == null;
        }

        public void OpenWindow<TViewModel>() where TViewModel : class, ISharedInstance
        {
            var lease = _pool.Acquire<TViewModel>();

            var model = getWindowViewModel.Invoke();

            model.SetModel(lease);
            model.Disposing.Subscribe(OnModelClose);
            var window = new AdditionalWindow
            {
                DataContext = model
            };
            window.Closing += (s, e) =>
            {
                model.Dispose();
            };
            window.Show();
        }

        public void OpenWindow(Type viewModel)
        {
            var lease = _pool.Acquire(viewModel);

            var model = getWindowViewModel.Invoke();
            model.Disposing.Subscribe(OnModelClose);
            model.SetModel(lease);

            var window = new AdditionalWindow
            {
                DataContext = model
            };

            OpenWindows.AddItem(model);

            window.Closing += (s, e) =>
            {
                model.Dispose();
            };
            window.Show();
        }

        /// <summary>Lets go of the views in the open windows. The settings stay, as this is done from there.</summary>
        /// <returns>The windows and what they showed, for LoadViews.</returns>
        internal List<(AdditionalWindowViewModel Window, Type View)> UnloadViews()
        {
            List<(AdditionalWindowViewModel Window, Type View)> unloaded =
                [.. OpenWindows.Where(x => x.ViewModel is not (null or SettingsViewModel)).Select(x => (x, x.ViewModel!.GetType()))];

            foreach (var (window, _) in unloaded)
                window.UnloadModel();
            return unloaded;
        }

        internal void LoadViews(List<(AdditionalWindowViewModel Window, Type View)> unloaded)
        {
            foreach (var (window, view) in unloaded.Where(x => OpenWindows.Contains(x.Window)))
                window.LoadModel(_pool.Acquire(view));

            // The settings, which were left open
            foreach (var window in OpenWindows)
                window.SetTitle();
        }

        private void OnModelClose(object? sender, AdditionalWindowViewModel e)
        {
            e.Disposing.Unsubscribe(OnModelClose);
            OpenWindows.RemoveItem(e);
        }

        internal void CloseWindows()
        {
            for (int i = OpenWindows.Count - 1; i >= 0; i--)
            {
                OpenWindows[i]?.CloseWindow.Invoke(this, EventArgs.Empty);
            }
        }
    }
}