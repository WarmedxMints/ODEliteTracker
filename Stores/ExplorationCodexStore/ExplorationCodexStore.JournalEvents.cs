using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Models;
using ODEliteTracker.Services.GalacticRegion;
using ODExobiology;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.Stores
{
    public sealed partial class ExplorationCodexStore
    {
        public override Dictionary<JournalTypeEnum, bool> EventsToParse
        {
            get => new()
            {
                { JournalTypeEnum.ScanOrganic, true },
                { JournalTypeEnum.SellOrganicData, true },
                { JournalTypeEnum.FSDJump, true },
                { JournalTypeEnum.CodexEntry, true },
                { JournalTypeEnum.Died, true },
                { JournalTypeEnum.GameModeChange, true },
            };
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            if (EventsToParse.ContainsKey(evt.EventType) == false)
                return;

            switch (evt.EventData)
            {
                case FSDJumpEvent.FSDJumpEventArgs fsdJump:
                    currentRegion = (GalacticRegions)RegionMap.FindRegion(fsdJump.StarPos.X, fsdJump.StarPos.Z).Id;
                    break;
                case CodexEntryEvent.CodexEntryEventArgs codex:
                    currentRegion = codex.Region;

                    if (codex.Category != "$Codex_Category_Biology;")
                        break;

                    if (string.IsNullOrEmpty(codex.Name))
                        break;

                    AddCodex(codex.Name);

                    var bioNames = ExoData.GetNames(codex.Name);

                    if (bioNames == null)
                        break;

                    if (OrganicScanItems.TryGetValue(bioNames.GenusCodex, out var items))
                    {
                        var item = items.FirstOrDefault(x => x.SpeciesCodex == bioNames.SpeciesCodex);

                        if (item is null)
                            return;

                        item.AddRegion(currentRegion, OrganicScanState.Discovered);

                        if (item.Variants.TryGetValue(currentRegion, out var variants))
                        {
                            var knownVariant = variants.FirstOrDefault(x => x.VariantCodex == codex.Name);

                            if (knownVariant == null)
                            {
                                knownVariant = new(codex.Name, codex.Name_Localised, currentRegion, OrganicScanState.Discovered);
                                variants.Add(knownVariant);
                            }

                            if (knownVariant.State < OrganicScanState.Discovered)
                                knownVariant.State = OrganicScanState.Discovered;

                            if (IsLive)
                                OnSpeciesUpdated?.Invoke(this, (bioNames.GenusCodex, currentRegion));
                        }
                    }
                    break;
                case ScanOrganicEvent.ScanOrganicEventArgs scanOrganic:
                    AddBioScan(scanOrganic);
                    if (string.IsNullOrEmpty(scanOrganic.Species) == false)
                        AddSpecies(scanOrganic.Species);
                    if (string.IsNullOrEmpty(scanOrganic.Variant) == false)
                        AddCodex(scanOrganic.Variant);
                    break;
                case SellOrganicDataEvent.SellOrganicDataEventArgs sellOrganic:
                    foreach (var organic in sellOrganic.BioData)
                    {
                        MarkBioSold(organic);
                    }
                    break;
                case GameModeChangeEvent.GameModeChangeEventArgs mode:
                    inOperation = string.Equals(mode.GameMode, "Operation", StringComparison.OrdinalIgnoreCase);
                    break;
                //Nothing is lost by dying in an operation
                case DiedEvent.DiedEventArgs when !inOperation:
                    MarkUnsoldLost();
                    break;
            }
        }
    }
}
