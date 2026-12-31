using ODEliteTracker.Localisation;
using ODEliteTracker.Stores;
using ODMVVM.Commands;
using ODMVVM.Events;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels
{
    public sealed class AdditionalWindowViewModel : ODObservableObject
    {
        private readonly MainViewModel mainViewModel;
        private readonly SettingsStore settings;
        private readonly LoadingViewModel loadingViewModel;
        private ISharedInstance? model;
        private InstanceLease? lease;

        public AdditionalWindowViewModel(MainViewModel mainViewModel, SettingsStore settings, LoadingViewModel loadingViewModel)
        {
            this.mainViewModel = mainViewModel;
            this.settings = settings;
            Model = this.loadingViewModel = loadingViewModel;
            this.loadingViewModel.Loading.Subscribe(OnLoading);
            ResetWindowPositionCommand = new ODRelayCommand((_) => ResetWindowPos());
            CloseWindowCommand = new ODRelayCommand(OnCloseWindow);
        }

        public ODEventHandler WindowPositionReset = new();
        public ODEventHandler CloseWindow = new();
        public ODEventHandler<AdditionalWindowViewModel> Disposing = new();

        public MainViewModel MainVM => mainViewModel;
        public ISharedInstance? ViewModel => model;
        public ISharedInstance? Model { get; private set; }
        public string Title { get; private set; } = string.Empty;
        public string? ModelName => model?.ToString();
        public double UiScale => mainViewModel.UiScale;
        public ODWindowPosition WindowPosition => model == null ? new() : settings.GetAdditionWindowPostion(Loc.InEnglish(model.ToString));

        public ICommand ResetWindowPositionCommand { get; }
        public ICommand CloseWindowCommand { get; }
        public void SetModel(InstanceLease lease)
        {
            this.lease = lease;
            var model = (ISharedInstance)lease.Instance;
            this.model = model;

            if (WindowPosition.IsZero)
                ResetWindowPos();

            SetTitle();
            loadingViewModel.StartLoading(this);

            model.SharedInstanceLive.Subscribe(OnModelLive);

            if (model.SharedIsLive)
                OnModelLive(this, true);
        }

        public void SetTitle()
        {
            Title = $"Elite Tracker v{App.AppVersion} - {model}";
            OnPropertyChanged(nameof(Title));
        }

        /// <summary>Lets go of the view, so that it is made again by LoadModel. The window stays open.</summary>
        public void UnloadModel()
        {
            StopListening();
            Model = loadingViewModel;
            OnPropertyChanged(nameof(Model));
            lease?.Dispose();
        }

        /// <summary>Unlike SetModel this leaves the loading screen of the other windows alone.</summary>
        public void LoadModel(InstanceLease lease)
        {
            this.lease = lease;
            model = (ISharedInstance)lease.Instance;

            if (WindowPosition.IsZero)
                ResetWindowPos();

            SetTitle();
            model.SharedInstanceLive.Subscribe(OnReloadedModelLive);

            if (model.SharedIsLive)
                OnReloadedModelLive(this, true);
        }

        private void StopListening()
        {
            model?.SharedInstanceLive.Unsubscribe(OnModelLive);
            model?.SharedInstanceLive.Unsubscribe(OnReloadedModelLive);
        }

        private void OnReloadedModelLive(object? sender, bool e)
        {
            Model = model;
            OnPropertyChanged(nameof(Model));
        }

        private void OnModelLive(object? sender, bool e)
        {
            loadingViewModel.FinishLoading(this);
            Model = model;
            OnPropertyChanged(nameof(Model));
        }

        private void OnLoading(object? sender, bool e)
        {
            if (sender == this)
                return;

            if (e)
            {
                Model = loadingViewModel;
                OnPropertyChanged(nameof(Model));
                return;
            }

            //Another window has finished. This one is told when its own view is ready
            if (model?.SharedIsLive != true)
                return;

            Model = model;
            OnPropertyChanged(nameof(Model));
        }
        public void ResetWindowPos()
        {
            ODWindowPosition.ResetWindowPosition(WindowPosition);
            WindowPositionReset?.Invoke(this, EventArgs.Empty);
        }
        private void OnCloseWindow(object? obj)
        {
            CloseWindow.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            StopListening();
            lease?.Dispose();
            Disposing.Invoke(this, this);
        }
    }
}