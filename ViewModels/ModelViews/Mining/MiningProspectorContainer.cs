using ODEliteTracker.Stores;
using ODMVVM.Events;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.Mining
{
    public sealed class MiningProspectorContainer : ODObservableObject, ISharedInstance
    {
        private readonly MiningDataStore miningData;

        public MiningProspectorContainer(MiningDataStore miningData)
        {
            this.miningData = miningData;
            this.miningData.StoreLive += OnStoreLive;
            this.miningData.LatestProspectorUpdated += OnProspectorUpdated;

            if (this.miningData.IsLive)
                OnStoreLive(this.miningData, true);
        }

        public void Dispose()
        {
            miningData.StoreLive -= OnStoreLive;
            miningData.LatestProspectorUpdated -= OnProspectorUpdated;
        }

        public bool SharedIsLive => miningData.IsLive;
        public ODEventHandler<bool> SharedInstanceLive { get; } = new();

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
                OnProspectorUpdated(miningData, EventArgs.Empty);
            SharedInstanceLive.Invoke(this, e);
        }

        private MiningProspectorVM? latestProspector;
        public MiningProspectorVM? LatestProspector
        {
            get => latestProspector;
            set
            {
                latestProspector = value;
                OnPropertyChanged(nameof(LatestProspector));
            }
        }

        private void OnProspectorUpdated(object? sender, EventArgs e)
        {
            if (miningData.LatestProspector != null)
            {
                LatestProspector = new MiningProspectorVM(miningData.LatestProspector);
                return;
            }

            LatestProspector = null;
        }
    }
}