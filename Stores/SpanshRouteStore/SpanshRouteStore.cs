using ODEliteTracker.Database;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Models.Spansh;
using ODEliteTracker.Services;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;

namespace ODEliteTracker.Stores
{
    public sealed partial class SpanshRouteStore : LogProcessorBase
    {
        public SpanshRouteStore(IManageJournalEvents parserStore,
                              IODDatabaseProvider odToolsDatabase,
                              SettingsStore settingsStore,
                              NotificationService notificationService,
                              AutoCopyService autoCopy,
                              SharedDataStore sharedData,
                              SpanshClient spanshClient)
        {
            this.parserStore = parserStore;
            this.settingsStore = settingsStore;
            this.notificationService = notificationService;
            this.autoCopy = autoCopy;
            this.sharedData = sharedData;
            this.spanshClient = spanshClient;
            databaseProvider = (ODEliteTrackerDatabaseProvider)odToolsDatabase;
            autoCopyRegistration = autoCopy.Register(AutoCopySource.Spansh, () => settingsStore.SpanshRouteSettings.AutoCopyMode, _ => GetNextToCopy());
            parserStore.RegisterLogProcessor(this);
        }

        private readonly IManageJournalEvents parserStore;
        private readonly SettingsStore settingsStore;
        private readonly NotificationService notificationService;
        private readonly AutoCopyService autoCopy;
        private readonly IDisposable autoCopyRegistration;
        private readonly SharedDataStore sharedData;
        private readonly SpanshClient spanshClient;
        private readonly ODEliteTrackerDatabaseProvider databaseProvider;
        private List<SpanshRouteContainer> containers = [];
        private string? currentSystemName;
        public ODEventHandler<SpanshTargetSystem?> OnCurrentTargetChanged = new();
        public ODEventHandler<SpanshRouteContainer?> OnCurrentContainerChanged = new();
        public override bool ShowLogParserActivity => false;
        public List<SpanshRouteContainer> Containers => containers;
        public SpanshRouteContainer? CurrentContainer { get; private set; }

        private SpanshTargetSystem? currentTarget;
        public SpanshTargetSystem? CurrentTarget
        {
            get => currentTarget;

            private set
            {
                if (currentTarget != value)
                {
                    currentTarget = value;
                    OnCurrentTargetChanged?.Invoke(this, currentTarget);
                }
            }
        }

        public SpanshTargetSystem? NextTarget
        {
            get
            {
                if (CurrentContainer is null || CurrentContainer.Targets.Count == 0 || CurrentContainer.CurrentIndex > CurrentContainer.Targets.Count - 2)
                {
                    return null;
                }

                return CurrentContainer.Targets[CurrentContainer.CurrentIndex + 1];
            }
        }
        public int CurrentIndex
        {
            get
            {
                if (CurrentContainer == null)
                    return -1;

                return CurrentContainer.CurrentIndex;
            }
            set
            {
                if (CurrentContainer == null)
                {

                    return;
                }

                var targets = CurrentContainer.Targets;

                if (targets == null || targets.Count == 0)
                {
                    CurrentContainer.CurrentIndex = 0;
                    return;
                }

                CurrentContainer.CurrentIndex = Math.Clamp(value, 0, targets.Count - 1);

                CurrentTarget = targets[CurrentContainer.CurrentIndex];
            }
        }

        public string SelectedShipName { get; set; } = string.Empty;

        public override string StoreName => "Spansh Route Store";

        public override void ClearData()
        {
            IsLive = false;
            containers.Clear();
            CurrentContainer = null;
            CurrentTarget = null;
            currentSystemName = null;
        }

        public override void Dispose()
        {
            autoCopyRegistration.Dispose();
            parserStore.UnregisterLogProcessor(this);
        }

        public override void SaveData()
        {
            SaveContainers();
        }

        public override void RunAfterParsingHistory()
        {
            var databaseContainers = databaseProvider.GetSpanshRoutes(settingsStore.SelectedCommanderID);
            containers = databaseContainers;

            CurrentContainer = Containers.OrderByDescending(x => x.LastUsed).FirstOrDefault();
            base.RunAfterParsingHistory();
        }

        /// <summary>
        /// The next system, if the current one is where the route has got to
        /// </summary>
        private string? GetNextToCopy()
        {
            if (CurrentContainer is null || CurrentIndex < 0 || CurrentIndex >= CurrentContainer.Targets.Count)
                return null;

            //Not known here until the first jump, if the app was opened after the game
            var system = currentSystemName ?? sharedData.CurrentSystem?.Name;

            return string.Equals(CurrentContainer.Targets[CurrentIndex].SystemName, system, StringComparison.OrdinalIgnoreCase) ? NextTarget?.SystemName : null;
        }

        internal void RefreshAutoCopy() => autoCopy.Refresh(AutoCopySource.Spansh);
    }
}