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
        public ODWindowPosition WindowPosition => model == null ? new() : settings.GetAdditionWindowPostion(model?.ToString());

        public ICommand ResetWindowPositionCommand { get; }
        public ICommand CloseWindowCommand { get; }
        public void SetModel(ISharedInstance model)
        {            
            this.model = model;
  
            if (WindowPosition.IsZero)
                ResetWindowPos();

            Title = $"Elite Tracker v{App.AppVersion} - {model}";
            loadingViewModel.StartLoading(this);

            model.SharedInstanceLive.Subscribe(OnModelLive);

            if (model.SharedIsLive)
                OnModelLive(this, true);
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
            model?.SharedInstanceLive.Unsubscribe(OnModelLive);
            Disposing.Invoke(this, this);
        }
    }
}
