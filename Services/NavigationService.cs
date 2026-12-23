using NLog;
using ODEliteTracker.Controls;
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
                ButtonIconGeometry = AppIcons.PopOut,
                TargetView = typeof(PopOutControlViewModel),
                ToolTip = "Overlays",
                Label = "Overlays"
            },
            new EliteStyleNavigationButton()
            {
               ButtonIconGeometry = AppIcons.Monitor,
                TargetView = typeof(NotificationSettingsViewModel),
                ToolTip = "Notification Settings",
                Label = "Notification Settings"
            },
            new EliteStyleNavigationButton()
            {
               ButtonIconGeometry = AppIcons.Settings,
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

            var newView = _pool.Acquire(type);
            return NavigateToView(newView);
        }

        internal void SwitchToLoadingAndReleaseInstance()
        {
            _currentView?.ModelLive.Unsubscribe(OnCurrentViewLive);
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
                if (CurrentView != null && CurrentView != loadingViewModel)
                    cachedView = CurrentView;

                loadingViewModel.StartLoading(this);
                CurrentView = loadingViewModel; // Setter fires CurrentViewChanged + OnPropertyChanged + CurrentViewLive
                return;
            }

            var target = _nextCurrentView ?? cachedView;
            _nextCurrentView = null;
            loadingViewModel.FinishLoading(this);
            CurrentView = target; // Setter fires CurrentViewChanged (highlights active button!) + OnPropertyChanged
        }

        protected override bool NavigateToView(InstanceLease newLease)
        {
            var currentView = CurrentView;
            _nextCurrentView?.ModelLive.Unsubscribe(OnCurrentViewLive);
            _currentLease?.Dispose();
            _currentLease = newLease;

            var targetView = newLease.Instance as ODViewModel;
            if (targetView == null)
                return false;

            targetView.NavigatedFrom(currentView);

            // Fast path: view is already live (e.g. SettingsViewModel, ToolsViewModel, LoadingViewModel)
            if (targetView.IsLive)
            {
                if (CanAddButton(targetView.GetType()))
                    AddButton(targetView.GetType());

                _nextCurrentView = targetView;
                Loading(false);
                return true;
            }

            // Async path: view needs to load — show LoadingViewModel until ModelLive fires true
            _nextCurrentView = targetView;
            targetView.ModelLive.Subscribe(OnCurrentViewLive);
            Loading(true);
            return true;
        }

        protected override void OnCurrentViewLive(object? sender, bool v)
        {
            if (!v || _nextCurrentView == null)
                return;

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
                    _nextCurrentView?.ModelLive.Unsubscribe(OnCurrentViewLive);
                    Loading(false);
                }
            });
        }

        public override void ShowLoadingScreen()
        {
            _nextCurrentView?.ModelLive.Unsubscribe(OnCurrentViewLive);
            _nextCurrentView = null;
            Loading(true);
        }
        //protected override void OnCurrentViewLive(object? sender, bool v)
        //{
        //    Application.Current.Dispatcher.InvokeAsync(async () =>
        //    {
        //        try
        //        {
        //            while (!CanChangeViews)
        //            {
        //                await Task.Delay(100);
        //            }

        //            if (_nextCurrentView != null && CanAddButton(_nextCurrentView.GetType()))
        //            {
        //                AddButton(_nextCurrentView.GetType());
        //            }
        //        }
        //        catch (Exception ex)
        //        {
        //            var logger = LogManager.GetCurrentClassLogger();
        //            logger.Error(ex, "Error changing views from Navigation Service");
        //        }
        //        finally
        //        {
        //            Loading(false);
        //            base.OnCurrentViewLive(sender, v);
        //        }
        //    });
        //}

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
            Geometry btnGeometry;
            switch (type.Name)
            {
                case nameof(MassacreMissionsViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/assassin.png", UriKind.Relative));
                    targetView = typeof(MassacreMissionsViewModel);
                    btnGeometry = AppIcons.Massacre;
                    toolTip = "Massacre Mission Tracker";
                    label = "Massacre Mission Tracker";
                    break;
                case nameof(TradeMissionViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/trade.png", UriKind.Relative));
                    btnGeometry = AppIcons.Trade;
                    targetView = typeof(TradeMissionViewModel);
                    toolTip = "Trade Mission Tracker";
                    label = "Trade Mission Tracker";
                    break;
                case nameof(ColonisationViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/ColonisationBtn.png", UriKind.Relative));
                    btnGeometry = AppIcons.Colonisation;
                    targetView = typeof(ColonisationViewModel);
                    toolTip = "Colonisation Tracker";
                    label = "Colonisation Tracker";
                    break;
                case nameof(BGSViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/bgs.png", UriKind.Relative));
                    btnGeometry = AppIcons.Bgs;
                    targetView = typeof(BGSViewModel);
                    toolTip = "BGS Tracker";
                    label = "BGS Tracker";
                    break;
                case nameof(PowerPlayViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/powerplay.png", UriKind.Relative));
                    btnGeometry = AppIcons.Powerplay;
                    targetView = typeof(PowerPlayViewModel);
                    toolTip = "Powerplay Tracker";
                    label = "Powerplay Tracker";
                    break;
                case nameof(MiningViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/Asteroid.png", UriKind.Relative));
                    btnGeometry = AppIcons.Mining;
                    targetView = typeof(MiningViewModel);
                    toolTip = "Mining Tracker";
                    label = "Mining Tracker";
                    break;
                case nameof(FleetCarrierViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/fleetcarrier.png", UriKind.Relative));
                    btnGeometry = AppIcons.FleetCarrier;
                    targetView = typeof(FleetCarrierViewModel);
                    toolTip = "Fleet Carrier Tracker";
                    label = "Fleet Carrier Tracker";
                    break;
                case nameof(SpanshViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/spanshbtn.png", UriKind.Relative));
                    btnGeometry = AppIcons.Spansh;
                    targetView = typeof(SpanshViewModel);
                    toolTip = "Spansh Route Parser";
                    label = "Spansh Route Parser";
                    break;
                case nameof(ExplorationViewModel):
                    buttonImage = new BitmapImage(new Uri("/Assets/Icons/Exploration.png", UriKind.Relative));
                    btnGeometry = AppIcons.Exploration;
                    targetView = typeof(ExplorationViewModel);
                    toolTip = "Exploration Tracker";
                    label = "Exploration Tracker";
                    break;
                case nameof(ToolsViewModel):
                    buttonImage = Application.Current.TryFindResource("ToolsSpannerGeometry") as DrawingImage ?? new();
                    btnGeometry = AppIcons.Tools;
                    targetView = typeof(ToolsViewModel);
                    toolTip = "Tools View";
                    label = "Tools View";
                    break;
                case nameof(HistoryViewModel):
                    buttonImage = new DrawingImage(new GeometryDrawing(Brushes.White, null, AppIcons.History));
                    btnGeometry = AppIcons.History;
                    targetView = typeof(HistoryViewModel);
                    toolTip = "History";
                    label = "History";
                    break;
                case nameof(EngineeringViewModel):
                    buttonImage = new DrawingImage(new GeometryDrawing(Brushes.White, null, AppIcons.Engineering));
                    btnGeometry = AppIcons.Engineering;
                    targetView = typeof(EngineeringViewModel);
                    toolTip = "Engineering Wishlist";
                    label = "Engineering Wishlist";
                    break;
                case nameof(SystemMapViewModel):
                    buttonImage = new DrawingImage(new GeometryDrawing(Brushes.White, null, AppIcons.SystemMap));
                    btnGeometry = AppIcons.SystemMap;
                    targetView = typeof(SystemMapViewModel);
                    toolTip = "System Map";
                    label = "System Map";
                    break;
                case nameof(ColonyPlannerViewModel):
                    buttonImage = new DrawingImage(new GeometryDrawing(Brushes.White, null, AppIcons.ColonyPlanner));
                    btnGeometry = AppIcons.ColonyPlanner;
                    targetView = typeof(ColonyPlannerViewModel);
                    toolTip = "Colony Planner";
                    label = "Colony Planner";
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
                ButtonIconGeometry = btnGeometry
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
                || type == typeof(ThemesViewModel)
                || FooterButtons.FirstOrDefault(x => x.TargetView == type) != null)
                return false;

            return MenuButtons.FirstOrDefault(x => x.TargetView == type) == null;
        }
    }
}