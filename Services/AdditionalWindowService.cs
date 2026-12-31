using ODEliteTracker.Models.CustomClasses;
using ODEliteTracker.Stores;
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
        private readonly SettingsStore settings;
        private bool closingAll;

        public AdditionalWindowService(ISharedInstancePool pool, Func<AdditionalWindowViewModel> getWindowViewModel, SettingsStore settings)
        {
            _pool = pool;
            this.settings = settings;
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

        public void OpenWindow(Type viewModel) => OpenWindow(viewModel, false);

        private void OpenWindow(Type viewModel, bool reopening)
        {
            var lease = _pool.Acquire(viewModel);

            var model = getWindowViewModel.Invoke();
            model.Disposing.Subscribe(OnModelClose);

            //The main window is loading its own view at the same time, so its loading screen is left alone
            if (reopening)
                model.LoadModel(lease);
            else
                model.SetModel(lease);

            var window = new AdditionalWindow
            {
                DataContext = model
            };

            OpenWindows.AddItem(model);

            var open = settings.GetOpenAdditionalWindows(settings.SelectedCommanderID);
            if (viewModel.FullName is { } name && !open.Contains(name))
                open.Add(name);

            window.Closing += (s, e) =>
            {
                model.Dispose();
            };
            window.Show();
        }

        /// <summary>Opens the windows that the commander had open.</summary>
        public void OpenSavedWindows(int commanderID)
        {
            if (commanderID == 0)
                return;

            foreach (var name in settings.GetOpenAdditionalWindows(commanderID).ToList())
            {
                //A view that is no longer in the app has no type
                if (typeof(AdditionalWindowService).Assembly.GetType(name) is { } type && CanOpenWindow(type))
                    OpenWindow(type, true);
            }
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

            //Only when the user closes it, so the rest open again next time
            if (!closingAll && e.ViewModel?.GetType().FullName is { } name)
                settings.GetOpenAdditionalWindows(settings.SelectedCommanderID).Remove(name);
        }

        internal void CloseWindows()
        {
            closingAll = true;
            try
            {
                for (int i = OpenWindows.Count - 1; i >= 0; i--)
                {
                    OpenWindows[i]?.CloseWindow.Invoke(this, EventArgs.Empty);
                }
            }
            finally
            {
                closingAll = false;
            }
        }
    }
}