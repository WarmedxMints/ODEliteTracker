using NLog;
using ODEliteTracker.Controls;
using ODEliteTracker.Controls.Navigation;
using ODEliteTracker.Localisation;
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
        //Set while the loading view is only up for another window that is opening
        private bool loadingForWindow;
        public override ObservableCollection<ODNavigationButton> MenuButtons { get; } = [];

        public override ObservableCollection<UtilNavigationButton> UtilButtons { get; } =
        [
            new UiScaleButton()
            {
            }.WithText(Loc.GetLive("Adjust UI Scale"), false)
        ];

        public override ObservableCollection<ODNavigationButton> FooterButtons { get; } =
        [
            new EliteStyleNavigationButton()
            {
                ButtonIconGeometry = AppIcons.PopOut,
                TargetView = typeof(PopOutControlViewModel),
            }.WithText(Loc.GetLive("Overlays")),
            new EliteStyleNavigationButton()
            {
               ButtonIconGeometry = AppIcons.Monitor,
                TargetView = typeof(NotificationSettingsViewModel),
            }.WithText(Loc.GetLive("Notification Settings")),
            new EliteStyleNavigationButton()
            {
               ButtonIconGeometry = AppIcons.Settings,
                TargetView = typeof(SettingsViewModel),
            }.WithText(Loc.GetLive("Settings")),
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
                //Already loading a view of its own, or for another window. There is no view to go back to
                if (_currentView == loadingViewModel)
                    return;

                loadingForWindow = true;
                cachedView = _currentView;

                _currentView = loadingViewModel;
                InvokeCurrentViewLive(this, false);
                OnPropertyChanged(nameof(CurrentView));
                return;
            }

            //The main window has moved on, or shows its next view itself once that has loaded
            if (!loadingForWindow || _currentView != loadingViewModel || _nextCurrentView != null)
                return;

            loadingForWindow = false;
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
            loadingForWindow = false;
            _currentView?.ModelLive.Unsubscribe(OnCurrentViewLive);
            _currentLease?.Dispose();
            _currentView = loadingViewModel;
            InvokeCurrentViewLive(this, false);
            loadingViewModel.StartLoading(this);
            OnPropertyChanged(nameof(CurrentView));
        }

        private void Loading(bool v)
        {
            loadingForWindow = false;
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
            Type targetView;
            LocalisedText text;
            Geometry btnGeometry;
            switch (type.Name)
            {
                case nameof(MassacreMissionsViewModel):
                    targetView = typeof(MassacreMissionsViewModel);
                    btnGeometry = AppIcons.Massacre;
                    text = Loc.GetLive("Massacre Mission Tracker");
                    break;
                case nameof(TradeMissionViewModel):
                    btnGeometry = AppIcons.Trade;
                    targetView = typeof(TradeMissionViewModel);
                    text = Loc.GetLive("Trade Mission Tracker");
                    break;
                case nameof(ColonisationViewModel):
                    btnGeometry = AppIcons.Colonisation;
                    targetView = typeof(ColonisationViewModel);
                    text = Loc.GetLive("Colonisation Tracker");
                    break;
                case nameof(BGSViewModel):
                    btnGeometry = AppIcons.Bgs;
                    targetView = typeof(BGSViewModel);
                    text = Loc.GetLive("BGS Tracker");
                    break;
                case nameof(PowerPlayViewModel):
                    btnGeometry = AppIcons.Powerplay;
                    targetView = typeof(PowerPlayViewModel);
                    text = Loc.GetLive("Powerplay Tracker");
                    break;
                case nameof(MiningViewModel):
                    btnGeometry = AppIcons.Mining;
                    targetView = typeof(MiningViewModel);
                    text = Loc.GetLive("Mining Tracker");
                    break;
                case nameof(FleetCarrierViewModel):
                    btnGeometry = AppIcons.FleetCarrier;
                    targetView = typeof(FleetCarrierViewModel);
                    text = Loc.GetLive("Fleet Carrier Tracker");
                    break;
                case nameof(SpanshViewModel):
                    btnGeometry = AppIcons.Spansh;
                    targetView = typeof(SpanshViewModel);
                    text = Loc.GetLive("Spansh Route Parser");
                    break;
                case nameof(ExplorationViewModel):
                    btnGeometry = AppIcons.Exploration;
                    targetView = typeof(ExplorationViewModel);
                    text = Loc.GetLive("Exploration Tracker");
                    break;
                case nameof(ToolsViewModel):
                    btnGeometry = AppIcons.Tools;
                    targetView = typeof(ToolsViewModel);
                    text = Loc.GetLive("Tools View");
                    break;
                case nameof(HistoryViewModel):
                    btnGeometry = AppIcons.History;
                    targetView = typeof(HistoryViewModel);
                    text = Loc.GetLive("History");
                    break;
                case nameof(CommanderLogsViewModel):
                    btnGeometry = AppIcons.CommanderLogs;
                    targetView = typeof(CommanderLogsViewModel);
                    text = Loc.GetLive("Commander Logs");
                    break;
                case nameof(EngineeringViewModel):
                    btnGeometry = AppIcons.Engineering;
                    targetView = typeof(EngineeringViewModel);
                    text = Loc.GetLive("Engineering Wishlist");
                    break;
                case nameof(SystemMapViewModel):
                    btnGeometry = AppIcons.SystemMap;
                    targetView = typeof(SystemMapViewModel);
                    text = Loc.GetLive("System Map");
                    break;
                case nameof(ColonyPlannerViewModel):
                    btnGeometry = AppIcons.ColonyPlanner;
                    targetView = typeof(ColonyPlannerViewModel);
                    text = Loc.GetLive("Colony Planner");
                    break;
                default:
                    button = new();
                    return false;
            }

            var style = Application.Current.TryFindResource("EliteContextMenuItemStyle") as Style;

            button = new EliteStyleNavigationButton
            {
                Name = $"{type.Name.ToLowerInvariant()}btn",
                TargetView = targetView,
                ButtonIconGeometry = btnGeometry
            };
            button.WithText(text);
            var menuItem = new MenuItem
            {
                CommandParameter = button,
                FontSize = 16,
                Style = style,
                Command = RemoveButtonCommand,
            };

            menuItem.SetBinding(HeaderedItemsControl.HeaderProperty, Loc.GetLive("Remove Button").CreateBinding());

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