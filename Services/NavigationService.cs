using NetTopologySuite.Geometries.Utilities;
using ODEliteTracker.Controls.Navigation;
using ODEliteTracker.ViewModels;
using ODMVVM.Commands;
using ODMVVM.Extensions;
using ODMVVM.Navigation.Controls;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ODEliteTracker.Services
{
    public sealed class NavigationService : ODNavigationService
    {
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

        public NavigationService(Func<Type, ODViewModel> odViewModelFactory) : base(odViewModelFactory)
        {
            AddButtonCommand = new ODRelayCommand<Type>(AddButton, (type) => CanAddButton(type));
            RemoveButtonCommand = new ODRelayCommand<EliteStyleNavigationButton>(RemoveButton, (button) => CurrentView?.GetType() != button.TargetView);
        }

        protected override bool NavigateToView(ODViewModel? newView)
        {
            var currentView = CurrentView;
            CurrentView = _viewModelFactory.Invoke(typeof(LoadingViewModel));
            if (newView?.GetType() == typeof(LoadingViewModel))
                return false;
            _nextCurrentView = newView;

            OnPropertyChanged(nameof(CurrentView));
            if (_nextCurrentView != null)
            {
                _nextCurrentView.ModelLive += OnCurrentViewLive;
                _nextCurrentView.NavigatedFrom(currentView);
            }

            return true;
        }

        protected override void OnCurrentViewLive(object? sender, bool v)
        {
            Task.Run(async () =>
            {
                while (!CanChangeViews)
                {
                    await Task.Delay(100);
                }

                Application.Current.Dispatcher.Invoke(() =>
                {
                    if (_nextCurrentView != null && CanAddButton(_nextCurrentView.GetType()))
                    {
                        AddButton(_nextCurrentView.GetType());
                    }
                    base.OnCurrentViewLive(sender, v);
                });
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
            if (type.BaseType != typeof(ODViewModel))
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
            if (type.BaseType != typeof(ODViewModel) 
                || type == typeof(ButtonAdderViewModel)
                || FooterButtons.FirstOrDefault(x => x.TargetView == type) != null)
                return false;

            return MenuButtons.FirstOrDefault(x => x.TargetView == type) == null;
        }
    }
}
