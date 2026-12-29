using EliteJournalReader;
using EliteJournalReader.Events;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.Stores
{
    public sealed partial class EngineeringDataStore
    {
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
            { JournalTypeEnum.StoredModules, true },
            { JournalTypeEnum.Statistics, true },
            { JournalTypeEnum.Rank, true },
            { JournalTypeEnum.Promotion, true },
        };
        public override Dictionary<JournalTypeEnum, bool> EventsToParse => _eventsToParse;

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
                    NoteDeal(broker);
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
                    NoteBought(bought);
                    break;
                case StoredModulesEvent.StoredModulesEventArgs stored:
                    NoteStored(stored);
                    break;
                case StatisticsEvent.StatisticsEventArgs statistics:
                    MercCoins = statistics.Bank_Account.MercCoins_Current;
                    if (IsLive)
                        MercCoinsUpdated.Invoke(this, EventArgs.Empty);
                    break;
                case RankEvent.RankEventArgs rank:
                    UpdateRanks(rank);
                    break;
                case PromotionEvent.PromotionEventArgs promotion:
                    UpdateRanks(promotion);
                    break;
                case EngineerProgressEvent.EngineerProgressEventArgs progress:
                    UpdateEngineers(progress);
                    break;
            }
        }
    }
}
