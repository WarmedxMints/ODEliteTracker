using ODEliteTracker.Services;
using ODMVVM.Navigation;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels
{
    public sealed class ButtonAdderViewModel : ODViewModel
    {
        public ButtonAdderViewModel(IODNavigationService navigationService)
        {
            NavigationService = (NavigationService)navigationService;
        }

        public override bool IsLive => true;

        public NavigationService NavigationService { get; }

        public override void Dispose()
        {
            
        }
    }
}
