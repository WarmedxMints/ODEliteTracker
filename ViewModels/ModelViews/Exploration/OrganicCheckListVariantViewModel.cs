using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODMVVM.Helpers;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    public class OrganicCheckListVariantViewModel : ODObservableObject
    {
        public string VariantCodex { get; }
        public string LocalName { get; }

        private OrganicScanState state;
        public OrganicScanState State
        {
            get => state;
            set
            {
                if (state != value)
                {
                    state = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(StateString));
                }
            }
        }

        public string StateString
        {
            get
            {
                if (state == OrganicScanState.None)
                    return string.Empty;
                return state.GetText();
            }
        }

        private bool isVisible = true;
        public bool IsVisible
        {
            get => isVisible;
            set
            {
                if (isVisible != value)
                {
                    isVisible = value;
                    OnPropertyChanged();
                }
            }
        }

        public OrganicCheckListVariantViewModel(OrganicCheckListItemVariant model)
        {
            VariantCodex = model.VariantCodex;
            LocalName = model.LocalName;
            state = model.State;
        }
    }
}