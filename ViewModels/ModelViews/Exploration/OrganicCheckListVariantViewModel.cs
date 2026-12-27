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

        private readonly Action<bool> setMarked;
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
                    OnPropertyChanged(nameof(IsFound));
                    OnPropertyChanged(nameof(CanMark));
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

        /// <summary>Ticking it is for a find that the journals don't have</summary>
        public bool IsFound
        {
            get => State >= OrganicScanState.Marked;
            set
            {
                if (IsFound != value && CanMark)
                    setMarked(value);
            }
        }
        public bool CanMark => State is OrganicScanState.None or OrganicScanState.Marked;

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

        public OrganicCheckListVariantViewModel(OrganicCheckListItemVariant model, Action<bool> setMarked)
        {
            this.setMarked = setMarked;
            VariantCodex = model.VariantCodex;
            LocalName = model.LocalName;
            state = model.State;
        }
    }
}