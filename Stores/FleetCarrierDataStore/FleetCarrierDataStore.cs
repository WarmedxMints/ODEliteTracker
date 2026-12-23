using ODEliteTracker.Models.FleetCarrier;
using ODEliteTracker.Services;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using ODMVVM.Utils;

namespace ODEliteTracker.Stores
{
    public sealed partial class FleetCarrierDataStore : LogProcessorBase
    {
        public FleetCarrierDataStore(IManageJournalEvents journalManager,
                                     SharedDataStore sharedData,
                                     NotificationService notificationService,
                                     SettingsStore settings)
        {
            this.journalManager = (JournalManager)journalManager;

            if (this.journalManager != null)
            {
                _ = this.journalManager.RegisterLogProcessor(this);
            }

            this.sharedData = sharedData;
            this.notificationService = notificationService;
            this.settings = settings;
            this.sharedData.MarketEvent += OnMarketEvent;
            fleetCarrierTimer.CountDownFinishedEvent += FleetCarrierTimer_CountDownFinishedEvent;
            squadFleetCarrierTimer.CountDownFinishedEvent += SquadFleetCarrierTimer_CountDownFinishedEvent;
        }

        private readonly JournalManager? journalManager;
        private readonly SharedDataStore sharedData;
        private readonly NotificationService notificationService;
        private readonly SettingsStore settings;
        private readonly CountdownTimer fleetCarrierTimer = new(new(0, 20, 0), new(0, 0, 1));
        private readonly CountdownTimer squadFleetCarrierTimer = new(new(0, 20, 0), new(0, 0, 1));
        private FleetCarrier? personalCarrierData;
        private FleetCarrier? squadCarrierData;

        private ulong dockedMarketId;

        public CarrierType SwitchableCarrierType
        {
            get => settings.CarrierSettings.SwitchableCarrierType;
            set
            {
                settings.CarrierSettings.SwitchableCarrierType = value;
                //Sent even if there's no data for this one, or the stock of the other would still be showing
                SwitchableCarrierStockUpdated?.Invoke(this, SwitchableCarrierData ?? new());
            }
        }

        public FleetCarrier? SwitchableCarrierData => SwitchableCarrierType switch
        {
            CarrierType.Personal => PersonalCarrierData,
            CarrierType.Squadron => SquadCarrierData,
            _ => null,
        };

        public FleetCarrier? PersonalCarrierData => personalCarrierData;
        public FleetCarrier? SquadCarrierData => squadCarrierData;

        public ODEventHandler<FleetCarrier> PersonalCarrierUpdated = new();
        public ODEventHandler<FleetCarrier> SquadCarrierUpdated = new();
        public ODEventHandler<FleetCarrier> PersonalCarrierStockUpdated = new();
        public ODEventHandler<FleetCarrier> SquadCarrierStockUpdated = new();
        public ODEventHandler<FleetCarrier> SwitchableCarrierStockUpdated = new();
        public ODEventHandler<FleetCarrier> PersonalCarrierDestinationUpdated = new();
        public ODEventHandler<FleetCarrier> SquadCarrierDestinationUpdated = new();

        public bool CanCallCAPI => journalManager?.CanCallCAPI ?? false;

        public override string StoreName => "Fleet Carrier";

        public override void ClearData()
        {
            personalCarrierData = null;
            squadCarrierData = null;
            dockedMarketId = 0;
            fleetCarrierTimer.Stop();

            if (this.journalManager != null)
            {
                this.journalManager.CAPILive -= JournalManager_CAPILive;
            }
        }

        public override void Dispose()
        {
            if (this.journalManager != null)
            {
                this.journalManager.CAPILive -= JournalManager_CAPILive;
            }
            this.sharedData.MarketEvent -= OnMarketEvent;
        }

        public override void RunAfterParsingHistory()
        {
            if (this.journalManager != null)
            {
                this.journalManager.CAPILive += JournalManager_CAPILive;

                if (this.journalManager.CAPIIsLive)
                {
                    _ = OnCAPILive(null, true);
                }
            }

            if (personalCarrierData != null && personalCarrierData.Destination.Arrived)
            {
                personalCarrierData.Destination = new();
            }

            if (squadCarrierData != null && squadCarrierData.Destination.Arrived)
            {
                squadCarrierData.Destination = new();
            }

            base.RunAfterParsingHistory();
        }
    }
}