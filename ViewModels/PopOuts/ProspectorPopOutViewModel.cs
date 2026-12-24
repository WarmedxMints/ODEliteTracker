using ODEliteTracker.Controls;
using System.Windows.Media;
using ODEliteTracker.Localisation;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Mining;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.PopOuts
{
    internal class ProspectorPopOutViewModel : PopOutViewModel
    {
        private readonly MiningDataStore miningData;
        private readonly InstanceLease<MiningProspectorContainer> prospectorLease;

        public ProspectorPopOutViewModel(MiningDataStore miningData, ISharedInstancePool pool)
        {
            this.miningData = miningData;

            prospectorLease = pool.Acquire<MiningProspectorContainer>();

            this.miningData.StoreLive += OnStoreLive;

            if (this.miningData.IsLive)
                OnStoreLive(this.miningData, true);
        }

        protected override void Dispose()
        {
            this.miningData.StoreLive -= OnStoreLive;
            prospectorLease.Dispose();
        }

        public override string Name => Loc.Get("Prospector");

        public override bool IsLive => miningData.IsLive;

        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.Prospector);

        public MiningProspectorContainer ProspectorContainer => prospectorLease.Instance;

        private void OnStoreLive(object? sender, bool e)
        {
            OnModelLive();
        }

        internal override void OnResetPosition(object? obj)
        {
            ODWindowPosition.ResetWindowPosition(Position, 300, 300);
        }
    }
}