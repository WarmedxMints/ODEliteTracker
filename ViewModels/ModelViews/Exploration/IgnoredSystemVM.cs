using ODEliteTracker.Models.Exploration;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    public sealed class IgnoredSystemVM(IgnoredSystem ignoredSystem) : ODObservableObject
    {
        public ulong Address => ignoredSystem.Address;
        public string Name => ignoredSystem.Name;
        public int CmdrId => ignoredSystem.CmdrId;
        private bool restore;
        public bool Restore { get => restore; set { restore = value; OnPropertyChanged(nameof(Restore)); } }
    }
}
