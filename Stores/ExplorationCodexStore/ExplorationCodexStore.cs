using EliteJournalReader;
using ODEliteTracker.Models.Exploration;
using ODExobiology;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;

namespace ODEliteTracker.Stores
{
    public sealed partial class ExplorationCodexStore : LogProcessorBase
    {
        private readonly Dictionary<GalacticRegions, List<string>> codexEntries = [];
        private readonly Dictionary<GalacticRegions, List<string>> speciesEntries = [];
        //The day before odyssey release
        private readonly DateTime historicAge = new(2021, 05, 18);
        private GalacticRegions currentRegion;
        private bool inOperation;
        public readonly Dictionary<string, List<OrganicChecklistItem>> OrganicScanItems = [];
        private readonly IManageJournalEvents journalManager;
        private readonly SettingsStore settings;
        public ODEventHandler OnOrganicScanDetailsUpdated = new();
        public ODEventHandler<(string genus, GalacticRegions region)> OnSpeciesUpdated = new();

        public ExplorationCodexStore(IManageJournalEvents journalManager, SettingsStore settings)
        {
            this.journalManager = journalManager;
            this.settings = settings;
            ExoData.Initialise();
            this.journalManager.RegisterLogProcessor(this);
            BuildDictionary();
        }

        public override string StoreName => "Exploration";

        public override DateTime GetJournalAge(DateTime defaultAge)
        {
            return historicAge;
        }

        public override void ClearData()
        {
            OrganicScanItems.Clear();
            speciesEntries.Clear();
            codexEntries.Clear();
            inOperation = false;
            BuildDictionary();
        }

        public override void Dispose()
        {
            this.journalManager.UnregisterLogProcessor(this);
        }
    }
}