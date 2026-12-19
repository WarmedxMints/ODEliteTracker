using ODEliteTracker.Stores;
using ODMVVM.Events;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.Mining
{
    public sealed class MiningCurrentSessionContainer : ODObservableObject, ISharedInstance
    {
        private readonly MiningDataStore miningData;
        private readonly Timer sessionTimeUpdateTimer;
        private bool disposed;

        public MiningCurrentSessionContainer(MiningDataStore miningData)
        {
            this.miningData = miningData;
            this.miningData.StoreLive += OnStoreLive;
            this.miningData.CurrentSessionUpdated += OnCurrentSessionUpdated;

            sessionTimeUpdateTimer = new Timer(OnUpdateTime, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

            if (this.miningData.IsLive)
                OnStoreLive(this.miningData, true);
        }

        public void Dispose()
        {
            disposed = true;
            miningData.StoreLive -= OnStoreLive;
            miningData.CurrentSessionUpdated -= OnCurrentSessionUpdated;
            sessionTimeUpdateTimer.Dispose();
        }

        public bool SharedIsLive => miningData.IsLive;
        public ODEventHandler<bool> SharedInstanceLive { get; } = new();

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
                OnCurrentSessionUpdated(miningData, EventArgs.Empty);
            SharedInstanceLive.Invoke(this, e);
        }

        public ODEventHandler SessionUpdated = new();

        private MiningSessionVM? currentSession;
        public MiningSessionVM? CurrentSession
        {
            get => currentSession;
            set
            {
                if (currentSession != null)
                    currentSession.IsSelected = false;
                currentSession = value;

                OnPropertyChanged(nameof(CurrentSession));
                SessionUpdated?.Invoke(this, EventArgs.Empty);
                if (currentSession == null)
                {
                    sessionTimeUpdateTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                    return;
                }
                sessionTimeUpdateTimer.Change(TimeSpan.Zero, new TimeSpan(0, 0, 1));
            }
        }

        private void OnCurrentSessionUpdated(object? sender, EventArgs e)
        {
            //An update can already be queued on the dispatcher when we are disposed
            if (disposed)
                return;

            if (currentSession == null)
            {
                if (miningData.CurrentSession != null)
                {
                    CurrentSession = new(miningData.CurrentSession);
                    return;
                }
                return;
            }

            if (miningData.CurrentSession == null)
            {
                if (CurrentSession != null)
                    CurrentSession.IsSelected = false;
                CurrentSession = null;
                return;
            }

            if (currentSession.Session == miningData.CurrentSession)
            {
                currentSession.SessionUpdated(miningData.CurrentSession);
                return;
            }

            CurrentSession = new(miningData.CurrentSession);
        }

        private void OnUpdateTime(object? state)
        {
            if (currentSession == null)
                return;

            currentSession.UpdateSessionTime();
        }
    }
}