using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Database;
using ODEliteTracker.Models.Engineering;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using ODMVVM.Helpers;
using ODMVVM.Helpers.Engineering;
using System.Collections.Concurrent;

namespace ODEliteTracker.Stores
{
    /// <summary>
    /// What the commander has for engineering: ship materials, merc coins and engineers.
    /// The game lists all of these at login, and the events after that keep them up to date.
    /// </summary>
    public sealed class EngineeringDataStore : LogProcessorBase
    {
        public EngineeringDataStore(IManageJournalEvents journalManager, IODDatabaseProvider databaseProvider)
        {
            this.journalManager = journalManager;
            this.databaseProvider = (ODEliteTrackerDatabaseProvider)databaseProvider;

            this.journalManager.RegisterLogProcessor(this);
        }

        private readonly IManageJournalEvents journalManager;
        private readonly ODEliteTrackerDatabaseProvider databaseProvider;
        private int currentCommanderId = -1;
        private bool inOperation;

        //Replaced whole at login so that a view never reads a half filled list
        private ConcurrentDictionary<string, int> materials = NewMaterials();
        private ConcurrentDictionary<string, EngineerStanding> engineers = NewEngineers();

        /// <summary>Counts by journal name. Anything missing is 0.</summary>
        public IReadOnlyDictionary<string, int> Materials => materials;
        /// <summary>
        /// Null until known. The journal has no event for earning coins, so any earned show up at the next login.
        /// </summary>
        public long? MercCoins { get; private set; }
        public IEnumerable<EngineerStanding> Engineers => engineers.Values;
        /// <summary>The ship engineers that can be visited, for <see cref="EngineerRoutePlanner"/>.</summary>
        public IEnumerable<Engineer> UnlockedShipEngineers
        {
            get
            {
                var unlocked = engineers.Values.Where(x => x.IsUnlocked).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                return EngineeringRecipes.Engineers.Where(x => unlocked.Contains(x.Name));
            }
        }

        public ODEventHandler MaterialsUpdated = new();
        public ODEventHandler MercCoinsUpdated = new();
        public ODEventHandler EngineersUpdated = new();

        public override string StoreName => "Engineering";

        private static readonly Dictionary<JournalTypeEnum, bool> _eventsToParse = new()
        {
            { JournalTypeEnum.GameModeChange, true },
            { JournalTypeEnum.Materials, true },
            { JournalTypeEnum.MaterialCollected, true },
            { JournalTypeEnum.MaterialDiscarded, true },
            { JournalTypeEnum.MaterialTrade, true },
            { JournalTypeEnum.MissionCompleted, true },
            { JournalTypeEnum.Synthesis, true },
            { JournalTypeEnum.TechnologyBroker, true },
            { JournalTypeEnum.ScientificResearch, true },
            { JournalTypeEnum.EngineerContribution, true },
            { JournalTypeEnum.EngineerCraft, true },
            { JournalTypeEnum.EngineerProgress, true },
            { JournalTypeEnum.ModuleBuy, true },
            { JournalTypeEnum.Statistics, true },
        };
        public override Dictionary<JournalTypeEnum, bool> EventsToParse => _eventsToParse;

        public int GetMaterialCount(string fdevName) => materials.GetValueOrDefault(fdevName);
        public EngineerStanding? GetEngineer(string name) => engineers.GetValueOrDefault(name);

        public override void RunBeforeParsingHistory(int currentCmdrId) => currentCommanderId = currentCmdrId;

        public override DateTime GetJournalAge(DateTime defaultAge)
        {
            //Nothing before the last login is needed, however long ago that was
            var logins = new[] { JournalTypeEnum.Materials, JournalTypeEnum.Statistics }
                .Select(x => databaseProvider.GetLatestEventTime(currentCommanderId, x));

            return logins.Min() ?? defaultAge;
        }

        public override void ClearData()
        {
            IsLive = false;
            materials = NewMaterials();
            engineers = NewEngineers();
            MercCoins = null;
            inOperation = false;
        }

        public override void Dispose()
        {
            journalManager.UnregisterLogProcessor(this);
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            switch (evt.EventData)
            {
                case GameModeChangeEvent.GameModeChangeEventArgs mode:
                    inOperation = string.Equals(mode.GameMode, "Operation", StringComparison.OrdinalIgnoreCase);
                    break;
                case MaterialsEvent.MaterialsEventArgs all:
                    SetMaterials([.. all.Raw ?? [], .. all.Manufactured ?? [], .. all.Encoded ?? []]);
                    break;
                case MaterialCollectedEvent.MaterialCollectedEventArgs collected:
                    ChangeMaterials([(collected.Name, collected.Category, collected.Count)]);
                    break;
                case MaterialDiscardedEvent.MaterialDiscardedEventArgs discarded:
                    ChangeMaterials([(discarded.Name, discarded.Category, -discarded.Count)]);
                    break;
                case MaterialTradeEvent.MaterialTradeEventArgs trade:
                    ChangeMaterials([(trade.Paid.Material, trade.Paid.Category, -trade.Paid.Quantity),
                                     (trade.Received.Material, trade.Received.Category, trade.Received.Quantity)]);
                    break;
                case MissionCompletedEvent.MissionCompletedEventArgs { MaterialsReward: not null } mission:
                    ChangeMaterials(mission.MaterialsReward.Select(x => (x.Name, (string?)x.Category, x.Count)));
                    break;
                case SynthesisEvent.SynthesisEventArgs synthesis:
                    SpendMaterials(synthesis.Materials);
                    break;
                case TechnologyBrokerEvent.TechnologyBrokerEventArgs broker:
                    SpendMaterials(broker.Materials);
                    break;
                case ScientificResearchEvent.ScientificResearchEventArgs research:
                    ChangeMaterials([(research.Name, research.Category, -research.Count)]);
                    break;
                case EngineerContributionEvent.EngineerContributionEventArgs { Material: not null } contribution:
                    ChangeMaterials([(contribution.Material, null, -contribution.Quantity)]);
                    break;
                case EngineerCraftEvent.EngineerCraftEventArgs craft:
                    SpendMaterials(craft.Ingredients);
                    SpendMercCoins(GetMercCoinCost(craft));
                    break;
                case ModuleBuyEvent.ModuleBuyEventArgs bought:
                    SpendMercCoins(bought.BuyMercCoinsPrice);
                    break;
                case StatisticsEvent.StatisticsEventArgs statistics:
                    MercCoins = statistics.Bank_Account.MercCoins_Current;
                    if (IsLive)
                        MercCoinsUpdated.Invoke(this, EventArgs.Empty);
                    break;
                case EngineerProgressEvent.EngineerProgressEventArgs progress:
                    UpdateEngineers(progress);
                    break;
            }
        }

        private static ConcurrentDictionary<string, int> NewMaterials() => new(StringComparer.OrdinalIgnoreCase);
        private static ConcurrentDictionary<string, EngineerStanding> NewEngineers() => new(StringComparer.OrdinalIgnoreCase);

        private void SetMaterials(IEnumerable<Material> all)
        {
            var updated = NewMaterials();

            foreach (var material in all)
                updated[material.Name] = material.Count;

            materials = updated;

            if (IsLive)
                MaterialsUpdated.Invoke(this, EventArgs.Empty);
        }

        private void SpendMaterials(IEnumerable<Material>? spent)
        {
            if (spent != null)
                ChangeMaterials(spent.Select(x => (x.Name, (string?)x.Category, -x.Count)));
        }

        //The same material can be listed twice in one event, so each is applied in turn
        private void ChangeMaterials(IEnumerable<(string Name, string? Category, int Change)> changes)
        {
            //Storage goes back to how it was when an operation ends, and the game then lists it again with any rewards
            if (inOperation)
                return;

            var changed = false;

            foreach (var (name, category, change) in changes)
            {
                if (string.IsNullOrEmpty(name) || change == 0 || !IsShipMaterial(name, category))
                    continue;

                var max = EliteShipMaterialHelper.GetMaterial(name).MaxCount ?? int.MaxValue;
                materials[name] = Math.Clamp(materials.GetValueOrDefault(name) + change, 0, max);
                changed = true;
            }

            if (changed && IsLive)
                MaterialsUpdated.Invoke(this, EventArgs.Empty);
        }

        //The same events are used for on foot items. The category lets in any ship material the game adds later
        private static bool IsShipMaterial(string name, string? category) =>
            EliteShipMaterialHelper.GetMaterial(name).Type != MaterialType.Unknown
            || category is "Raw" or "Manufactured" or "Encoded"
                or "$MICRORESOURCE_CATEGORY_Elements;" or "$MICRORESOURCE_CATEGORY_Manufactured;" or "$MICRORESOURCE_CATEGORY_Encoded;";

        //The journal leaves the coins out of a craft, so they come from the recipe. Experimental effects don't cost any
        private static int GetMercCoinCost(EngineerCraftEvent.EngineerCraftEventArgs craft)
        {
            if (!string.IsNullOrEmpty(craft.ApplyExperimentalEffect))
                return 0;

            return EngineeringRecipes.GetBlueprint(craft.BlueprintName)?.Grades.FirstOrDefault(x => x.Grade == craft.Level)?.MercCoins ?? 0;
        }

        private void SpendMercCoins(int spent)
        {
            if (spent <= 0 || MercCoins == null)
                return;

            MercCoins = Math.Max(0, MercCoins.Value - spent);

            if (IsLive)
                MercCoinsUpdated.Invoke(this, EventArgs.Empty);
        }

        private void UpdateEngineers(EngineerProgressEvent.EngineerProgressEventArgs progress)
        {
            //Every engineer is listed at login, then one at a time as they change. Matched by name, as some journals leave out the ID
            if (progress.Engineers != null)
            {
                var updated = NewEngineers();

                foreach (var engineer in progress.Engineers.Where(x => !string.IsNullOrEmpty(x.Engineer)))
                    updated[engineer.Engineer] = GetStanding(engineer, null);

                engineers = updated;
            }
            else if (!string.IsNullOrEmpty(progress.Engineer))
            {
                engineers[progress.Engineer] = GetStanding(progress, engineers.GetValueOrDefault(progress.Engineer));
            }

            if (IsLive)
                EngineersUpdated.Invoke(this, EventArgs.Empty);
        }

        private static EngineerStanding GetStanding(EngineerProgressEvent.EngineerProgressEventArgs progress, EngineerStanding? previous)
        {
            //Going up a rank only gives the new rank, which needs the engineer to be unlocked
            var status = Enum.TryParse<EngineerProgress>(progress.Progress, true, out var parsed) ? parsed
                : progress.Progress == null && progress.Rank > 0 ? EngineerProgress.Unlocked
                : previous?.Progress ?? EngineerProgress.Unknown;

            return new(progress.EngineerID, progress.Engineer, status,
                       progress.Rank ?? previous?.Rank ?? 0, progress.RankProgress ?? 0);
        }
    }
}
