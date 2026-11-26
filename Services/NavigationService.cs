using NLog;
using ODEliteTracker.Controls.Navigation;
using ODEliteTracker.ViewModels;
using ODMVVM.Commands;
using ODMVVM.Extensions;
using ODMVVM.Navigation.Controls;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ODEliteTracker.Services
{
    public sealed class NavigationService : ODNavigationService
    {
        private InstanceLease? loadingLease;
        private readonly LoadingViewModel loadingViewModel;
        private ODViewModel? cachedView;
        public override ObservableCollection<ODNavigationButton> MenuButtons { get; } = [];

        public override ObservableCollection<UtilNavigationButton> UtilButtons { get; } =
        [
            new UiScaleButton()
            {
                Label = "Adjust UI Scale"
            }
        ];

        public override ObservableCollection<ODNavigationButton> FooterButtons { get; } =
        [
            new EliteStyleNavigationButton()
            {
                ButtonImage = new BitmapImage(new Uri("/Assets/Icons/PopOutBtn.png", UriKind.Relative)),
                TargetView = typeof(PopOutControlViewModel),
                ToolTip = "Overlays",
                Label = "Overlays"
            },
            new EliteStyleNavigationButton()
            {
                ButtonImage = new BitmapImage(new Uri("/Assets/Notifications/monitor.png", UriKind.Relative)),
                TargetView = typeof(NotificationSettingsViewModel),
                ToolTip = "Notification Settings",
                Label = "Notification Settings"
            },
            new EliteStyleNavigationButton()
            {
                ButtonImage = new BitmapImage(new Uri("/Assets/Icons/settings.png", UriKind.Relative)),
                TargetView = typeof(SettingsViewModel),
                ToolTip = "Settings",
                Label = "Settings"
            },
        ];

        public ICommand AddButtonCommand { get; }
        public ICommand RemoveButtonCommand { get; }
        public override bool CanChangeViews { get; set; } = false;

        public NavigationService(ISharedInstancePool pool, LoadingViewModel loadingViewModel) : base(pool)
        {
            AddButtonCommand = new ODRelayCommand<Type>(AddButton, (type) => CanAddButton(type));
            RemoveButtonCommand = new ODRelayCommand<EliteStyleNavigationButton>(RemoveButton, (button) => CurrentView?.GetType() != button.TargetView);
            this.loadingViewModel = loadingViewModel;
            this.loadingViewModel.Loading.Subscribe(OnLoading);
        }

        private void OnLoading(object? sender, bool e)
        {
            if (sender == this)
                return;

            if (e)
            {
                cachedView = _currentView;

                _currentView = loadingViewModel;
                InvokeCurrentViewLive(this, false);
                OnPropertyChanged(nameof(CurrentView));
                return;
            }

            _currentView = cachedView;
            InvokeCurrentViewLive(this, true);
            OnPropertyChanged(nameof(CurrentView));
        }

        public override bool NavigateTo<TOdViewModel>()
        {
            if (CurrentView != null && CurrentView.GetType() == typeof(TOdViewModel))
                return false;

            if (typeof(TOdViewModel) == typeof(LoadingViewModel))
            {
                Loading(true);
                return false;
            }
            //var newView = _viewModelFactory.Invoke(typeof(TOdViewModel));
            var newView = _pool.Acquire<TOdViewModel>();
            return NavigateToView(newView);
        }

        public override bool NavigateTo(Type type)
        {
            if (type.IsAssignableFrom(typeof(ODViewModel)))
                return false;

            if (CurrentView != null && CurrentView.GetType() == type)
                return false;

            if (type == typeof(LoadingViewModel))
            {
                Loading(true);
                return false;
            }
            //var newView = _viewModelFactory.Invoke(type);
            var newView = _pool.Acquire(type);
            return NavigateToView(newView);
        }

        internal void SwitchToLoadingAndReleaseInstance()
        {
            _currentLease?.Dispose();
            _currentView = loadingViewModel;
            InvokeCurrentViewLive(this, false);
            loadingViewModel.StartLoading(this);
            OnPropertyChanged(nameof(CurrentView));
        }

        private void Loading(bool v)
        {
            if (v)
            {
                cachedView = _currentView;
                _currentView = loadingViewModel;
                InvokeCurrentViewLive(this, false);
                loadingViewModel.StartLoading(this);
                OnPropertyChanged(nameof(CurrentView));
                return;
            }

            _currentView = cachedView;
            loadingViewModel.FinishLoading(this);
            OnPropertyChanged(nameof(CurrentView));

        }
        protected override bool NavigateToView(InstanceLease newLease)
        {
            var currentView = CurrentView;
            //var loadingView = newLease.Instance.GetType() == typeof(LoadingViewModel);
            //var lease = loadingView ? newLease : _pool.Acquire<LoadingViewModel>();
            //loadingLease?.Dispose();
            //loadingLease = lease;
            //CurrentView = loadingLease.Instance as ODViewModel;
            //if (loadingView)
            //{                
            //    return false;
            //}
            //var oldLease = _currentLease;
            _currentLease?.Dispose();
            _currentLease = newLease;
            _nextCurrentView = newLease.Instance as ODViewModel;

            if (_nextCurrentView != null)
            {
                _nextCurrentView.ModelLive.Subscribe(OnCurrentViewLive);
                _nextCurrentView.NavigatedFrom(currentView);
            }
            Loading(true);
            return true;
        }

        protected override void OnCurrentViewLive(object? sender, bool v)
        {
            Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    while (!CanChangeViews)
                    {
                        await Task.Delay(100);
                    }

                    if (_nextCurrentView != null && CanAddButton(_nextCurrentView.GetType()))
                    {
                        AddButton(_nextCurrentView.GetType());
                    }
                }
                catch (Exception ex)
                {
                    var logger = LogManager.GetCurrentClassLogger();
                    logger.Error(ex, "Error changing views from Navigation Service");
                }
                finally
                {
                    //loadingLease?.Dispose();
                    Loading(false);
                    base.OnCurrentViewLive(sender, v);
                }
            });
        }

        public override void AddButtons(IEnumerable<Type> types)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                foreach (var type in types)
                {
                    if (CanAddButton(type) && GetButton(type, out EliteStyleNavigationButton button))
                    {
                        MenuButtons.AddItem(button);
                    }
                }
            });
        }
        public override void AddButton(Type type)
        {
            if (type.IsAssignableFrom(typeof(ODViewModel)))
            {
                return;
            }
            Application.Current.Dispatcher.Invoke(() =>
            {
                if (GetButton(type, out EliteStyleNavigationButton button))
                {
                    MenuButtons.AddItem(button);
                    InvokeButtonAdded(button);
                }               
            });
        }

        private bool GetButton(Type type, out EliteStyleNavigationButton button)
        {
            ImageSource buttonImage;
            Type targetView;
            string toolTip;
            string label;
            switch (type.Name)
            {
                case nameof(MassacreMissionsViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/assassin.png", UriKind.Relative));
                    targetView = typeof(MassacreMissionsViewModel);
                    toolTip = "Massacre Mission Tracker";
                    label = "Massacre Mission Tracker";
                    break;
                case nameof(TradeMissionViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/trade.png", UriKind.Relative));
                    targetView = typeof(TradeMissionViewModel);
                    toolTip = "Trade Mission Tracker";
                    label = "Trade Mission Tracker";
                    break;
                case nameof(ColonisationViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/ColonisationBtn.png", UriKind.Relative));
                    targetView = typeof(ColonisationViewModel);
                    toolTip = "Colonisation Tracker";
                    label = "Colonisation Tracker";
                    break;
                case nameof(BGSViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/bgs.png", UriKind.Relative));
                    targetView = typeof(BGSViewModel);
                    toolTip = "BGS Tracker";
                    label = "BGS Tracker";
                    break;
                case nameof(PowerPlayViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/powerplay.png", UriKind.Relative));
                    targetView = typeof(PowerPlayViewModel);
                    toolTip = "Powerplay Tracker";
                    label = "Powerplay Tracker";
                    break;
                case nameof(MiningViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/Asteroid.png", UriKind.Relative));
                    targetView = typeof(MiningViewModel);
                    toolTip = "Mining Tracker";
                    label = "Mining Tracker";
                    break;
                case nameof(FleetCarrierViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/fleetcarrier.png", UriKind.Relative));
                    targetView = typeof(FleetCarrierViewModel);
                    toolTip = "Fleet Carrier Tracker";
                    label = "Fleet Carrier Tracker";
                    break;
                case nameof(SpanshViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/spanshbtn.png", UriKind.Relative));
                    targetView = typeof(SpanshViewModel);
                    toolTip = "Spansh Route Parser";
                    label = "Spansh Route Parser";
                    break;
                case nameof(ExplorationViewModel):
                     buttonImage = new BitmapImage(new Uri("/Assets/Icons/Exploration.png", UriKind.Relative));
                    targetView = typeof(ExplorationViewModel);
                    toolTip = "Exploration Tracker";
                    label = "Exploration Tracker";
                    break;
                default:
                    button = new();
                    return false;
            }

            var style = Application.Current.TryFindResource("EliteContextMenuItemStyle") as Style;    

            button = new EliteStyleNavigationButton
            {
                Name = $"{toolTip.Replace(" ", "").ToLower()}btn",
                ButtonImage = buttonImage,
                TargetView = targetView,
                ToolTip = toolTip,
                Label = label,
            };
            var menuItem = new MenuItem
            {
                Header = "Remove Button",
                CommandParameter = button,
                FontSize = 16,
                Style = style,
                Command = RemoveButtonCommand,
            };

            var contextMenu = new ContextMenu()
            {
                Items = { menuItem },
            };
            button.ContextMenu = contextMenu;
            return true;
        }

        private void RemoveButton(EliteStyleNavigationButton button)
        {
            if (MenuButtons.RemoveItem(button))
            {
                InvokeButtonRemoved(button);
            }
        }

        public override bool CanAddButton(Type type)
        {
            if (type.IsAssignableFrom(typeof(ODViewModel)) 
                || type == typeof(ButtonAdderViewModel)
                || FooterButtons.FirstOrDefault(x => x.TargetView == type) != null)
                return false;

            return MenuButtons.FirstOrDefault(x => x.TargetView == type) == null;
        }
    }
}
