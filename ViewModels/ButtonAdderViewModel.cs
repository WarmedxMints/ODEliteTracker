using ODEliteTracker.Controls.Navigation;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODMVVM.Commands;
using ODMVVM.Navigation;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels
{
    public sealed class ButtonAdderViewModel : ODViewModel
    {
        public override string ToString()
        {
            return "View Adder";
        }

        public ButtonAdderViewModel(NavigationService navigationService, SettingsStore settingsStore, AdditionalWindowService additionalWindowService)
        {
            NavigationService = (NavigationService)navigationService;

            MoveButtonUpCommand = new ODRelayCommand<EliteStyleNavigationButton>(MoveButtonUp,
                (button) =>
                {
                    if (selectedButton == null)
                        return false;

                    return NavigationService.MenuButtons.IndexOf(button) > 0;
                });

            MoveButtonDownCommand = new ODRelayCommand<EliteStyleNavigationButton>(MoveButtonDown,
                (button) =>
                {
                    if (selectedButton == null)
                        return false;

                    return NavigationService.MenuButtons.IndexOf(button) < NavigationService.MenuButtons.Count - 1;
                });

          

            this.settingsStore = settingsStore;
            this.additionalWindowService = additionalWindowService;
            selectedButton = navigationService.MenuButtons.FirstOrDefault() as EliteStyleNavigationButton;
        }

        public override bool IsLive => true;

        public NavigationService NavigationService { get; }

        private EliteStyleNavigationButton? selectedButton;
        private readonly SettingsStore settingsStore;
        private readonly AdditionalWindowService additionalWindowService;

        public AdditionalWindowService AdditionalWindowService => additionalWindowService;
        public EliteStyleNavigationButton? SelectedButton { get => selectedButton; set { selectedButton = value; OnPropertyChanged(nameof(SelectedButton)); } }

        public ICommand MoveButtonUpCommand { get; }
        public ICommand MoveButtonDownCommand { get; }     

        private void MoveButtonUp(EliteStyleNavigationButton button)
        {
            var index = NavigationService.MenuButtons.IndexOf(button);

            if (index < 1)
                return;

            NavigationService.MenuButtons.Move(index, index - 1);
        }

        private void MoveButtonDown(EliteStyleNavigationButton button)
        {
            var index = NavigationService.MenuButtons.IndexOf(button);

            if (index >= NavigationService.MenuButtons.Count - 1)
                return;

            NavigationService.MenuButtons.Move(index, index + 1);
        }

        private void OnOpenNewWindow(Type type)
        {
            additionalWindowService.OpenWindow(type);
        }

        public override void Dispose()
        {
            settingsStore.MenuButtons.Clear();

            foreach(var button in NavigationService.MenuButtons)
            {
                settingsStore.MenuButtons.Add(button.TargetView);                    
            }
        }
    }
}
